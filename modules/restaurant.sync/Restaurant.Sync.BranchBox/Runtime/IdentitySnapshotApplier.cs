using Microsoft.EntityFrameworkCore;
using Restaurant.Shared.Entities;
using Restaurant.Sync.Dtos;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.Identity.EntityFrameworkCore;
using Volo.Abp.PermissionManagement;
using Volo.Abp.PermissionManagement.EntityFrameworkCore;
using Volo.Abp.Timing;

namespace Restaurant.Sync.Runtime
{
    /// <summary>
    /// bkz. REST-297 - kimlik snapshot'ını kutuya yazar.
    ///
    /// <para>
    /// <b>Kullanıcı birleştirilir, yetki kümesi AYNALANIR.</b> Kullanıcılar delta geldiği için
    /// upsert edilir; roller, izinler ve yetkili kullanıcı listesi ise tam geldiği için yerel
    /// karşılıkları buluttakine birebir eşitlenir. Aradaki fark güvenlik farkıdır: bir izin
    /// merkezde geri alındığında kutu bunu ancak "listede yok" diyerek öğrenebilir, çünkü
    /// <c>PermissionGrant</c> denetim alanı taşımaz ve silinmesi iz bırakmaz.
    /// </para>
    ///
    /// <para>
    /// <b>Parola hash'ine dokunulmaz.</b> Snapshot'ta böyle bir alan yok; kutudaki kullanıcı
    /// satırında <c>PasswordHash</c> boş kalır ve parolayla giriş kutuda hiçbir zaman çalışmaz
    /// (bkz. ADR.md → Kullanıcı kimliği).
    /// </para>
    /// </summary>
    public class IdentitySnapshotApplier : IIdentitySnapshotApplier, ITransientDependency
    {
        private readonly IDbContextProvider<IIdentityDbContext> _identityDbContextProvider;
        private readonly IDbContextProvider<IPermissionManagementDbContext> _permissionDbContextProvider;
        private readonly IRepository<UserPin, Guid> _userPinRepository;
        private readonly IClock _clock;

        public IdentitySnapshotApplier(
            IDbContextProvider<IIdentityDbContext> identityDbContextProvider,
            IDbContextProvider<IPermissionManagementDbContext> permissionDbContextProvider,
            IRepository<UserPin, Guid> userPinRepository,
            IClock clock)
        {
            _identityDbContextProvider = identityDbContextProvider;
            _permissionDbContextProvider = permissionDbContextProvider;
            _userPinRepository = userPinRepository;
            _clock = clock;
        }

        public async Task<int> ApplyAsync(
            IdentitySnapshotDto snapshot,
            CancellationToken cancellationToken = default)
        {
            var identityDbContext = await _identityDbContextProvider.GetDbContextAsync();
            var applied = 0;

            // SIRA ÖNEMLİ: şubeler ve roller kullanıcılardan ÖNCE yazılır. Kullanıcı-rol ve
            // kullanıcı-şube atamaları bu satırlara yabancı anahtarla bağlı; ters sırada ilk
            // senkron FK ihlaliyle düşer (testte fiilen düştü).
            if (snapshot.ContainsAuthorizationSet)
            {
                applied += await MirrorOrganizationUnitsAsync(
                    identityDbContext, snapshot.OrganizationUnits, cancellationToken);
                applied += await MirrorRolesAsync(identityDbContext, snapshot.Roles, cancellationToken);
            }

            foreach (var user in snapshot.Users)
            {
                applied += await UpsertUserAsync(identityDbContext, user, cancellationToken);
                applied += await UpsertPinAsync(user, cancellationToken);
            }

            // İzinler ve pasifleştirme kullanıcılardan SONRA: izin kaydının anahtarı kullanıcı
            // kimliğidir ve pasifleştirme yerel kullanıcı satırlarını okur.
            if (snapshot.ContainsAuthorizationSet)
            {
                applied += await MirrorPermissionGrantsAsync(snapshot.PermissionGrants, cancellationToken);
                applied += await DeactivateUnauthorizedUsersAsync(
                    identityDbContext, snapshot.AuthorizedUserIds, cancellationToken);
            }

            return applied;
        }

        /* ========================================
         * KULLANICI
         * ======================================== */

        private static async Task<int> UpsertUserAsync(
            IIdentityDbContext dbContext,
            IdentityUserSnapshotDto dto,
            CancellationToken cancellationToken)
        {
            var user = await dbContext.Users
                .Include(u => u.Roles)
                .Include(u => u.OrganizationUnits)
                .FirstOrDefaultAsync(u => u.Id == dto.Id, cancellationToken);

            if (user == null)
            {
                // Katalog applier'ındaki gibi korumalı ctor ile üretilemez: ABP'nin parametresiz
                // ctor'u Roles ve OrganizationUnits koleksiyonlarını KURMUYOR, setter'ları da dış
                // assembly'ye kapalı. Böyle üretilen kullanıcıda ilk AddRole çağrısı NullReference
                // verir. Genel ctor bu koleksiyonları kurar; kalan alanlar yine SetValues ile
                // yazılır, yani kural uygulama yine buluta ait kalır.
                user = new IdentityUser(dto.Id, dto.UserName, dto.Email);

                var newEntry = dbContext.Entry(user);
                newEntry.CurrentValues.SetValues(dto);
                newEntry.Property(nameof(IdentityUser.Id)).CurrentValue = dto.Id;

                await dbContext.Users.AddAsync(user, cancellationToken);
            }
            else
            {
                // Adı eşleşen alanlar yazılır; DTO'da OLMAYAN alanlar korunur. PasswordHash tam da
                // bu yüzden hiç dokunulmadan (boş) kalır.
                dbContext.Entry(user).CurrentValues.SetValues(dto);
            }

            SyncRoleAssignments(user, dto.RoleIds);
            SyncOrganizationUnitAssignments(user, dto.OrganizationUnitIds);

            return 1;
        }

        private static void SyncRoleAssignments(IdentityUser user, List<Guid> roleIds)
        {
            foreach (var existing in user.Roles.Select(r => r.RoleId).Except(roleIds).ToList())
            {
                user.RemoveRole(existing);
            }

            foreach (var roleId in roleIds.Where(id => !user.IsInRole(id)))
            {
                user.AddRole(roleId);
            }
        }

        private static void SyncOrganizationUnitAssignments(IdentityUser user, List<Guid> organizationUnitIds)
        {
            foreach (var existing in user.OrganizationUnits
                         .Select(o => o.OrganizationUnitId)
                         .Except(organizationUnitIds)
                         .ToList())
            {
                user.RemoveOrganizationUnit(existing);
            }

            foreach (var organizationUnitId in organizationUnitIds
                         .Where(id => !user.IsInOrganizationUnit(id)))
            {
                user.AddOrganizationUnit(organizationUnitId);
            }
        }

        /* ========================================
         * PIN
         * ======================================== */

        /// <summary>
        /// PIN kullanıcıyla bire birdir (<c>UserPin.Id == UserId</c>).
        ///
        /// Hash DEĞİŞMEDİYSE dokunulmaz: <c>ChangeHash</c> başarısız deneme sayacını sıfırlar ve
        /// her senkron turunda çağrılsaydı, kutudaki PIN kilidi senkron aralığında kendiliğinden
        /// açılırdı — deneme sınırı fiilen kalkardı.
        /// </summary>
        private async Task<int> UpsertPinAsync(
            IdentityUserSnapshotDto dto,
            CancellationToken cancellationToken)
        {
            var existing = await _userPinRepository.FindAsync(dto.Id, cancellationToken: cancellationToken);

            if (dto.PinHash.IsNullOrWhiteSpace())
            {
                if (existing == null)
                {
                    return 0;
                }

                // Merkezde PIN kaldırılmış; kutuda bırakmak iptal edilmiş bir PIN'le girişe izin
                // vermek olurdu.
                await _userPinRepository.DeleteAsync(existing, autoSave: false, cancellationToken);
                return 1;
            }

            if (existing == null)
            {
                await _userPinRepository.InsertAsync(
                    new UserPin(dto.Id, dto.PinHash!, dto.PinSetAt ?? _clock.Now),
                    autoSave: false,
                    cancellationToken);
                return 1;
            }

            if (existing.PinHash == dto.PinHash)
            {
                return 0;
            }

            existing.ChangeHash(dto.PinHash!, dto.PinSetAt ?? _clock.Now);
            await _userPinRepository.UpdateAsync(existing, autoSave: false, cancellationToken);

            return 1;
        }

        /* ========================================
         * YETKİ KÜMESİ (AYNALAMA)
         * ======================================== */

        /// <summary>
        /// Şubeleri aynalar. Kutu yalnız kendi şubesini ve atalarını görür; buradaki liste zaten
        /// o kapsamla sınırlıdır.
        ///
        /// Kapsam dışı kalan şube satırı SİLİNMEZ, yalnız eklenir/güncellenir: kutuda o şubeye
        /// bağlı geçmiş kayıtlar (iş günü, kasa, sipariş) duruyor olabilir ve satırı silmek
        /// denetim izini kırardı. Şube ağacındaki daralma girişi de etkilemez — girişi belirleyen
        /// yetkili kullanıcı listesidir.
        /// </summary>
        private static async Task<int> MirrorOrganizationUnitsAsync(
            IIdentityDbContext dbContext,
            List<OrganizationUnitSnapshotDto> units,
            CancellationToken cancellationToken)
        {
            var applied = 0;

            foreach (var dto in units)
            {
                var existing = await dbContext.OrganizationUnits
                    .FirstOrDefaultAsync(ou => ou.Id == dto.Id, cancellationToken);

                if (existing == null)
                {
                    // Code'un setter'ı iç erişimli; genel ctor onu boş bırakır ve SetValues yazar.
                    var unit = new OrganizationUnit(dto.Id, dto.DisplayName, dto.ParentId);
                    var entry = dbContext.Entry(unit);
                    entry.CurrentValues.SetValues(dto);
                    entry.Property(nameof(OrganizationUnit.Id)).CurrentValue = dto.Id;

                    await dbContext.OrganizationUnits.AddAsync(unit, cancellationToken);
                }
                else
                {
                    dbContext.Entry(existing).CurrentValues.SetValues(dto);
                }

                applied++;
            }

            return applied;
        }

        private static async Task<int> MirrorRolesAsync(
            IIdentityDbContext dbContext,
            List<IdentityRoleSnapshotDto> roles,
            CancellationToken cancellationToken)
        {
            var applied = 0;
            var incomingIds = roles.Select(r => r.Id).ToList();

            var local = await dbContext.Roles.ToListAsync(cancellationToken);

            // Merkezde silinen rol FİZİKSEL olarak silinir: IdentityRole soft delete değildir,
            // "silindi" işaretlenecek bir alanı yoktur.
            foreach (var stale in local.Where(r => !incomingIds.Contains(r.Id)))
            {
                dbContext.Roles.Remove(stale);
                applied++;
            }

            foreach (var dto in roles)
            {
                var existing = local.FirstOrDefault(r => r.Id == dto.Id);

                if (existing == null)
                {
                    var role = (IdentityRole)Activator.CreateInstance(typeof(IdentityRole), nonPublic: true)!;
                    var entry = dbContext.Entry(role);
                    entry.CurrentValues.SetValues(dto);
                    entry.Property(nameof(IdentityRole.Id)).CurrentValue = dto.Id;

                    await dbContext.Roles.AddAsync(role, cancellationToken);
                }
                else
                {
                    dbContext.Entry(existing).CurrentValues.SetValues(dto);
                }

                applied++;
            }

            return applied;
        }

        /// <summary>
        /// İzin kayıtlarını aynalar. Doğal anahtar <c>(ProviderName, ProviderKey, Name)</c>;
        /// <c>Id</c> iki tarafta farklı olabilir ve karşılaştırmaya girmez.
        /// </summary>
        private async Task<int> MirrorPermissionGrantsAsync(
            List<PermissionGrantSnapshotDto> grants,
            CancellationToken cancellationToken)
        {
            var dbContext = await _permissionDbContextProvider.GetDbContextAsync();
            var applied = 0;

            var incoming = grants
                .Select(g => (g.ProviderName, g.ProviderKey, g.Name))
                .ToHashSet();

            var local = await dbContext.PermissionGrants.ToListAsync(cancellationToken);
            var localKeys = local
                .Select(g => (g.ProviderName, g.ProviderKey, g.Name))
                .ToHashSet();

            foreach (var stale in local.Where(g =>
                         !incoming.Contains((g.ProviderName, g.ProviderKey, g.Name))))
            {
                dbContext.PermissionGrants.Remove(stale);
                applied++;
            }

            foreach (var dto in grants.Where(g =>
                         !localKeys.Contains((g.ProviderName, g.ProviderKey, g.Name))))
            {
                await dbContext.PermissionGrants.AddAsync(
                    new PermissionGrant(Guid.NewGuid(), dto.Name, dto.ProviderName, dto.ProviderKey),
                    cancellationToken);
                applied++;
            }

            return applied;
        }

        /// <summary>
        /// Şubeden çıkarılmış kullanıcıyı pasifleştirir.
        ///
        /// Kullanıcı SİLİNMEZ: kutuda o kullanıcının açtığı iş günü, kasa oturumu ve siparişler
        /// duruyor olabilir ve denetim izinin kırılmaması gerekir. Pasifleştirme girişi kapatır,
        /// geçmişi korur.
        /// </summary>
        private static async Task<int> DeactivateUnauthorizedUsersAsync(
            IIdentityDbContext dbContext,
            List<Guid> authorizedUserIds,
            CancellationToken cancellationToken)
        {
            var stale = await dbContext.Users
                .Where(u => u.IsActive && !authorizedUserIds.Contains(u.Id))
                .ToListAsync(cancellationToken);

            foreach (var user in stale)
            {
                dbContext.Entry(user).Property(nameof(IdentityUser.IsActive)).CurrentValue = false;
            }

            return stale.Count;
        }
    }
}
