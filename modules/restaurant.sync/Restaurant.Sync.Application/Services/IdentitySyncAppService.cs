using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using Restaurant.Devices.Services;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Services;
using Restaurant.Sync.Application.ChangeFeed;
using Restaurant.Sync.ChangeFeed;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Auditing;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.PermissionManagement;
using Volo.Abp.Settings;

namespace Restaurant.Sync.Application.Services
{
    /// <summary>
    /// bkz. REST-297 - kutuya yerel giriş için gereken kimlik verisini veren servis.
    ///
    /// <para>
    /// <b>Kapsam şubenin kendisi ve ATALARI.</b> Bulutta bir kullanıcının eriştiği şubeler,
    /// atandığı şube ve onun ALTLARIdır (bkz. <c>CurrentOrganizationUnitAccessor</c>). Kutunun
    /// sorusu bunun tersidir: "bu şubede kim çalışabilir?" — cevap, bu şubeye ya da onun bir
    /// üstüne atanmış herkestir. Yalnız şubenin kendisine bakılsaydı, bölge müdürü kendi
    /// şubesinde giriş yapamazdı.
    /// </para>
    ///
    /// <para>
    /// <b>Parola hash'i hiçbir koşulda taşınmaz</b> (bkz. ADR.md → Kullanıcı kimliği). DTO'da
    /// böyle bir alan yok; burada da <c>SetValues</c> gibi otomatik bir eşleme yapılmaz, alanlar
    /// tek tek yazılır ki ileride eklenen bir alan sessizce sızmasın.
    /// </para>
    /// </summary>
    public class IdentitySyncAppService : AppService, IIdentitySyncAppService
    {
        /// <summary>Katalogla aynı gerekçe: saat kaymasını ve aynı tick'teki yazımları masseder.</summary>
        public static readonly TimeSpan OverlapWindow = TimeSpan.FromSeconds(5);

        /// <summary>Tur başına azami kullanıcı. Sınıra takılırsa <c>HasMore</c> döner.</summary>
        public const int MaxUsersPerRun = 500;

        private readonly IRepository<BranchBox, Guid> _boxRepository;
        private readonly BranchBoxManager _boxManager;
        private readonly IRepository<IdentityUser, Guid> _userRepository;
        private readonly IRepository<IdentityRole, Guid> _roleRepository;
        private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
        private readonly IRepository<PermissionGrant, Guid> _permissionGrantRepository;
        private readonly IRepository<UserPin, Guid> _userPinRepository;
        private readonly IDataFilter _dataFilter;
        private readonly ICurrentTenant _currentTenant;
        private readonly SyncChangeFeedReader _changeFeed;
        private readonly ISettingProvider _settings;

        public IdentitySyncAppService(
            IRepository<BranchBox, Guid> boxRepository,
            BranchBoxManager boxManager,
            IRepository<IdentityUser, Guid> userRepository,
            IRepository<IdentityRole, Guid> roleRepository,
            IRepository<OrganizationUnit, Guid> organizationUnitRepository,
            IRepository<PermissionGrant, Guid> permissionGrantRepository,
            IRepository<UserPin, Guid> userPinRepository,
            IDataFilter dataFilter,
            ICurrentTenant currentTenant,
            SyncChangeFeedReader changeFeed,
            ISettingProvider settings)
        {
            _boxRepository = boxRepository;
            _boxManager = boxManager;
            _userRepository = userRepository;
            _roleRepository = roleRepository;
            _organizationUnitRepository = organizationUnitRepository;
            _permissionGrantRepository = permissionGrantRepository;
            _userPinRepository = userPinRepository;
            _dataFilter = dataFilter;
            _currentTenant = currentTenant;
            _changeFeed = changeFeed;
            _settings = settings;
        }

        /// <summary>
        /// Kutu tanınmıyorsa veya iptal edilmişse istisna DEĞİL, boş bir snapshot döner: kutu
        /// "ulaşamıyorum" ile "tanınmıyorum" durumlarını ayırt edebilmelidir (bkz. ADR.md → revoke).
        /// </summary>
        [AllowAnonymous]
        [DisableAuditing]
        public async Task<IdentitySnapshotDto> GetIdentityAsync(IdentitySyncRequestDto input)
        {
            // Kutu isteği hiçbir şube bağlamı taşımaz; kaydı bulmak için şube filtresi kapatılır.
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var box = await _boxRepository.FindAsync(input.BoxId);

                if (box == null)
                {
                    return NotAccepted(isRevoked: false);
                }

                if (box.Status == BranchBoxStatus.Revoked)
                {
                    return NotAccepted(isRevoked: true);
                }

                // bkz. REST-320 - seviye AÇIKÇA Connectable: kimlik snapshot'ı aktivasyondan
                // ÖNCE gelir (karar b — kullanıcı/rol/izin pakete girmez, kendi kanalıyla taşınır)
                // ve bootstrap orkestratörü onu paketten önce sonuna kadar koşturur. Varsayılan
                // (Active) seviyesiyle kanal, tam da ihtiyaç duyulduğu anda reddediliyordu: kutu
                // o sırada tanım gereği Enrolled/Syncing'dir.
                if (!await _boxManager.ValidateCredentialAsync(
                        input.BoxId, input.Credential, BranchBoxAccessLevel.Connectable))
                {
                    return NotAccepted(isRevoked: false);
                }

                // Kiracı kutunun KAYDINDAN gelir; istekte taşınsaydı çalınmış bir sır başka
                // kiracının kullanıcı listesini açardı.
                using (_currentTenant.Change(box.TenantId))
                {
                    if (await _settings.GetAsync<bool>(SyncSettings.IdentityChangeFeedEnabled))
                    {
                        return await BuildFeedSnapshotAsync(box, input);
                    }
                    return await BuildSnapshotAsync(box.OrganizationUnitId, input.Since);
                }
            }
        }

        private async Task<IdentitySnapshotDto> BuildFeedSnapshotAsync(
            BranchBox box, IdentitySyncRequestDto input)
        {
            var page = await _changeFeed.ReadAsync(box.TenantId, box.OrganizationUnitId, box.Id,
                SyncChangeFeedChannel.Identity, input.FeedGeneration, input.AfterSequence);

            var authorizationChanged = page.Entries.Any(x =>
                x.ProjectionKind is SyncChangeFeedProjectionKinds.Role or
                    SyncChangeFeedProjectionKinds.Permission or
                    SyncChangeFeedProjectionKinds.OrganizationUnit);

            IdentitySnapshotDto snapshot;
            if (page.IsFullSnapshot || authorizationChanged)
            {
                snapshot = await BuildSnapshotAsync(box.OrganizationUnitId, since: null, unbounded: true);
                snapshot.IsFullSnapshot = true;
            }
            else
            {
                var userIds = page.Entries
                    .Where(x => x.ProjectionKind is SyncChangeFeedProjectionKinds.User or SyncChangeFeedProjectionKinds.Pin)
                    .Select(x => x.ProjectionId)
                    .ToHashSet();
                snapshot = await BuildIdentityDeltaAsync(box.OrganizationUnitId, userIds);
            }

            ApplyFeedMetadata(snapshot, page);
            return snapshot;
        }

        private async Task<IdentitySnapshotDto> BuildIdentityDeltaAsync(
            Guid organizationUnitId, IReadOnlyCollection<Guid> userIds)
        {
            var snapshot = new IdentitySnapshotDto
            {
                Accepted = true,
                ServerTime = Clock.Now,
                Version = Clock.Now,
                IsFullSnapshot = false,
                ContainsAuthorizationSet = true
            };
            var scopeIds = await ResolveScopeAsync(organizationUnitId);
            using (_dataFilter.Disable<ISoftDelete>())
            {
                snapshot.Users = await LoadUsersAsync(scopeIds, null, new List<DateTime>(), userIds, unbounded: true);
                snapshot.OrganizationUnits = await LoadOrganizationUnitsAsync(scopeIds);
                snapshot.AuthorizedUserIds = await LoadAuthorizedUserIdsAsync(scopeIds);
                snapshot.Roles = await LoadRolesAsync();
                snapshot.PermissionGrants = await LoadPermissionGrantsAsync(snapshot.Roles, snapshot.AuthorizedUserIds);
            }
            return snapshot;
        }

        private static void ApplyFeedMetadata(IdentitySnapshotDto snapshot, SyncChangeFeedPage page)
        {
            snapshot.UsesChangeFeed = true;
            snapshot.FeedGeneration = page.Generation;
            snapshot.FromSequence = page.Entries.Count == 0 ? page.ToSequence : page.Entries[0].Sequence;
            snapshot.ToSequence = page.ToSequence;
            snapshot.MinAvailableSequence = page.MinAvailableSequence;
            snapshot.ResetRequired = page.ResetRequired;
            snapshot.HasMore = page.HasMore;
            snapshot.Changes = page.Entries.Select(x => new SyncChangeFeedEnvelopeDto
            {
                Id = x.Id,
                Sequence = x.Sequence,
                ProjectionKind = x.ProjectionKind,
                ProjectionId = x.ProjectionId,
                Operation = x.Operation,
                OccurredAt = x.OccurredAt
            }).ToList();
        }

        private async Task<IdentitySnapshotDto> BuildSnapshotAsync(
            Guid organizationUnitId, DateTime? since, bool unbounded = false)
        {
            var snapshot = new IdentitySnapshotDto
            {
                Accepted = true,
                IsRevoked = false,
                ServerTime = Clock.Now,
                IsFullSnapshot = since == null
            };

            var scopeIds = await ResolveScopeAsync(organizationUnitId);

            // Şubeye hiç kullanıcı atanmamışsa erken çıkmak YANLIŞ olurdu: kutunun yerelindeki
            // eski kullanıcıların pasifleşmesi tam da boş bir yetkili listesiyle olur.
            using (_dataFilter.Disable<ISoftDelete>())
            {
                var stamps = new List<DateTime>();
                var users = await LoadUsersAsync(scopeIds, since, stamps, ids: null, unbounded);

                snapshot.Users = users;
                snapshot.HasMore = !unbounded && users.Count >= MaxUsersPerRun;

                // Sürüm, DÖNEN kayıtların en büyük damgasıdır; hiç kayıt yoksa sunucu saati.
                snapshot.Version = stamps.Count > 0 ? stamps.Max() : snapshot.ServerTime;

                // Yetki kümesi HER sayfada taşınır. Yalnız son sayfada gönderilseydi, sayfalı ilk
                // senkronda kullanıcılar henüz inmemiş rollere ve şubelere atanmaya çalışılır ve
                // yabancı anahtar ihlaliyle düşerdi. Küme zaten sayfaya değil tüm kapsama göre
                // hesaplanıyor, dolayısıyla her sayfada göndermek aynı doğru sonucu verir.
                snapshot.ContainsAuthorizationSet = true;
                snapshot.OrganizationUnits = await LoadOrganizationUnitsAsync(scopeIds);
                snapshot.AuthorizedUserIds = await LoadAuthorizedUserIdsAsync(scopeIds);
                snapshot.Roles = await LoadRolesAsync();
                snapshot.PermissionGrants = await LoadPermissionGrantsAsync(
                    snapshot.Roles, snapshot.AuthorizedUserIds);
            }

            return snapshot;
        }

        /* ========================================
         * KAPSAM
         * ======================================== */

        /// <summary>
        /// Şubenin kendisi ve tüm ATALARI. ABP'de <c>OrganizationUnit.Code</c> hiyerarşiktir
        /// ("00001.00002.00003"); ata kodları bu kodun nokta sınırındaki önekleridir.
        /// </summary>
        private async Task<List<Guid>> ResolveScopeAsync(Guid organizationUnitId)
        {
            var scope = new List<Guid> { organizationUnitId };

            var branch = await _organizationUnitRepository.FindAsync(organizationUnitId);
            if (branch == null || branch.Code.IsNullOrWhiteSpace())
            {
                return scope;
            }

            var segments = branch.Code.Split('.');
            if (segments.Length <= 1)
            {
                return scope;
            }

            var ancestorCodes = new List<string>();
            for (var length = 1; length < segments.Length; length++)
            {
                ancestorCodes.Add(string.Join('.', segments.Take(length)));
            }

            var ouQuery = await _organizationUnitRepository.GetQueryableAsync();
            var ancestorIds = await AsyncExecuter.ToListAsync(
                ouQuery.Where(ou => ancestorCodes.Contains(ou.Code)).Select(ou => ou.Id));

            scope.AddRange(ancestorIds);

            return scope.Distinct().ToList();
        }

        /* ========================================
         * YÜKLEYİCİLER
         * ======================================== */

        private async Task<List<IdentityUserSnapshotDto>> LoadUsersAsync(
            List<Guid> scopeIds, DateTime? since, List<DateTime> stamps,
            IReadOnlyCollection<Guid>? ids = null, bool unbounded = false)
        {
            var effectiveSince = since?.Subtract(OverlapWindow);

            var userQuery = await _userRepository.GetQueryableAsync();

            // Rol ve şube atamaları ayrı navigasyondur; Include olmadan materyalize edilen
            // kullanıcıda bu koleksiyonlar NULL gelir ve snapshot rolsüz iner — kutuda herkesin
            // yetkisiz kalması demektir.
            var query = userQuery
                .Include(u => u.Roles)
                .Include(u => u.OrganizationUnits)
                .Where(u => u.OrganizationUnits.Any(ou => scopeIds.Contains(ou.OrganizationUnitId)));

            if (ids != null)
            {
                query = query.Where(u => ids.Contains(u.Id));
            }

            if (effectiveSince.HasValue)
            {
                var sinceValue = effectiveSince.Value;

                query = query.Where(u => (u.LastModificationTime ?? u.CreationTime) > sinceValue);
            }

            var ordered = query.OrderBy(u => u.LastModificationTime ?? u.CreationTime);
            var users = await AsyncExecuter.ToListAsync(
                unbounded ? ordered : ordered.Take(MaxUsersPerRun));

            if (users.Count == 0)
            {
                return new List<IdentityUserSnapshotDto>();
            }

            foreach (var user in users)
            {
                stamps.Add(user.LastModificationTime ?? user.CreationTime);
            }

            var userIds = users.Select(u => u.Id).ToList();

            var pinQuery = await _userPinRepository.GetQueryableAsync();
            // Çağıran soft delete filtresini KAPATIYOR (silinmiş kullanıcı IsDeleted=true ile
            // gitmeli). PIN için bu yanlış: silinmiş PIN'in hash'i kutuya aktif PIN olarak iner.
            // Silinmiş PIN "PIN yok" (null) olarak gider; kutu kendi satırını kaldırır.
            var pins = await AsyncExecuter.ToListAsync(
                pinQuery.Where(p => userIds.Contains(p.Id) && !p.IsDeleted));

            return users.Select(user =>
            {
                var pin = pins.FirstOrDefault(p => p.Id == user.Id);

                return new IdentityUserSnapshotDto
                {
                    Id = user.Id,
                    IsDeleted = user.IsDeleted,
                    UserName = user.UserName,
                    NormalizedUserName = user.NormalizedUserName,
                    Name = user.Name,
                    Surname = user.Surname,
                    Email = user.Email,
                    NormalizedEmail = user.NormalizedEmail,
                    EmailConfirmed = user.EmailConfirmed,
                    PhoneNumber = user.PhoneNumber,
                    IsActive = user.IsActive,
                    LockoutEnabled = user.LockoutEnabled,
                    LockoutEnd = user.LockoutEnd,
                    AccessFailedCount = user.AccessFailedCount,
                    ShouldChangePasswordOnNextLogin = user.ShouldChangePasswordOnNextLogin,
                    SecurityStamp = user.SecurityStamp,
                    RoleIds = user.Roles.Select(r => r.RoleId).ToList(),
                    // Kullanıcı hedef şubeye ek olarak başka şubelere de atanmış olabilir.
                    // Snapshot yalnız hedef şube ve atalarını taşıdığı için kapsam dışı bir OU
                    // kimliğini göndermek kutuda AbpUserOrganizationUnits FK ihlali üretir;
                    // ayrıca kutuya ilgisiz organizasyon kapsamını sızdırır.
                    OrganizationUnitIds = user.OrganizationUnits
                        .Where(o => scopeIds.Contains(o.OrganizationUnitId))
                        .Select(o => o.OrganizationUnitId)
                        .ToList(),
                    PinHash = pin?.PinHash,
                    PinSetAt = pin?.PinSetAt
                };
            }).ToList();
        }

        /// <summary>
        /// Şubede giriş yapabilecek TÜM kullanıcı kimlikleri. Silinmiş kullanıcı buraya girmez;
        /// kutu onu zaten delta'dan <c>IsDeleted</c> ile öğrenir.
        /// </summary>
        private async Task<List<Guid>> LoadAuthorizedUserIdsAsync(List<Guid> scopeIds)
        {
            using (_dataFilter.Enable<ISoftDelete>())
            {
                var userQuery = await _userRepository.GetQueryableAsync();

                return await AsyncExecuter.ToListAsync(
                    userQuery
                        .Where(u => u.OrganizationUnits.Any(ou => scopeIds.Contains(ou.OrganizationUnitId)))
                        .Select(u => u.Id));
            }
        }

        /// <summary>
        /// Kutunun şubesi ve ataları. Yalnız bu kapsam iner: tüm şube ağacını göndermek, bir
        /// şubedeki kutuya zincirin bütün organizasyon yapısını vermek olurdu.
        /// </summary>
        private async Task<List<OrganizationUnitSnapshotDto>> LoadOrganizationUnitsAsync(List<Guid> scopeIds)
        {
            var ouQuery = await _organizationUnitRepository.GetQueryableAsync();
            var units = await AsyncExecuter.ToListAsync(ouQuery.Where(ou => scopeIds.Contains(ou.Id)));

            return units.Select(ou => new OrganizationUnitSnapshotDto
            {
                Id = ou.Id,
                ParentId = ou.ParentId,
                Code = ou.Code,
                DisplayName = ou.DisplayName
            }).ToList();
        }

        private async Task<List<IdentityRoleSnapshotDto>> LoadRolesAsync()
        {
            var roleQuery = await _roleRepository.GetQueryableAsync();
            var roles = await AsyncExecuter.ToListAsync(roleQuery);

            return roles.Select(role => new IdentityRoleSnapshotDto
            {
                Id = role.Id,
                Name = role.Name,
                NormalizedName = role.NormalizedName,
                IsDefault = role.IsDefault,
                IsStatic = role.IsStatic,
                IsPublic = role.IsPublic
            }).ToList();
        }

        /// <summary>
        /// Yalnız bu kutuyu ilgilendiren izinler: gönderilen rollerin ve gönderilen kullanıcıların
        /// kayıtları. İstemci (<c>C</c>) sağlayıcısı taşınmaz — kutuda istemci kavramı yoktur.
        ///
        /// ABP'de rol kaydının anahtarı rol ADIdır, kullanıcınınki kimliğin metin hâlidir.
        /// </summary>
        private async Task<List<PermissionGrantSnapshotDto>> LoadPermissionGrantsAsync(
            List<IdentityRoleSnapshotDto> roles,
            List<Guid> userIds)
        {
            var roleNames = roles.Select(r => r.Name).ToList();
            var userKeys = userIds.Select(id => id.ToString()).ToList();

            var grantQuery = await _permissionGrantRepository.GetQueryableAsync();

            var grants = await AsyncExecuter.ToListAsync(
                grantQuery.Where(g =>
                    (g.ProviderName == RolePermissionValueProvider.ProviderName
                        && roleNames.Contains(g.ProviderKey))
                    || (g.ProviderName == UserPermissionValueProvider.ProviderName
                        && userKeys.Contains(g.ProviderKey))));

            return grants.Select(g => new PermissionGrantSnapshotDto
            {
                Name = g.Name,
                ProviderName = g.ProviderName,
                ProviderKey = g.ProviderKey
            }).ToList();
        }

        private IdentitySnapshotDto NotAccepted(bool isRevoked)
        {
            return new IdentitySnapshotDto
            {
                Accepted = false,
                IsRevoked = isRevoked,
                ServerTime = Clock.Now,
                Version = default
            };
        }
    }
}
