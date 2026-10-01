using Microsoft.EntityFrameworkCore;
using Restaurant.Shared.Entities;
using Restaurant.Sync.Dtos;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.Identity.EntityFrameworkCore;
using Volo.Abp.MultiTenancy;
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
        private readonly IDataFilter _dataFilter;
        private readonly ICurrentTenant _currentTenant;

        public IdentitySnapshotApplier(
            IDbContextProvider<IIdentityDbContext> identityDbContextProvider,
            IDbContextProvider<IPermissionManagementDbContext> permissionDbContextProvider,
            IRepository<UserPin, Guid> userPinRepository,
            IClock clock,
            IDataFilter dataFilter,
            ICurrentTenant currentTenant)
        {
            _identityDbContextProvider = identityDbContextProvider;
            _permissionDbContextProvider = permissionDbContextProvider;
            _userPinRepository = userPinRepository;
            _clock = clock;
            _dataFilter = dataFilter;
            _currentTenant = currentTenant;
        }

        public async Task<int> ApplyAsync(
            IdentitySnapshotDto snapshot,
            CancellationToken cancellationToken = default)
        {
            var identityDbContext = await _identityDbContextProvider.GetDbContextAsync();
            var applied = 0;
            var tenantId = _currentTenant.Id;

            // Eski kutu sürümleri mirror satırlarını TenantId=null yazmış olabilir. Normal
            // tenant filtresi bu satırları gizler ve aynı PK ile yeniden INSERT denenmesine yol
            // açar. Mirror kendi kapsamını kimliklerden açıkça kurduğu için burada filtresiz
            // okuyup null satırları yapılandırılmış tenant'a geçirmek güvenli ve idempotenttir.
            using var tenantFilterScope = _dataFilter.Disable<IMultiTenant>();

            // Silinmiş satırlar da görünmeli: bulut silinmiş kullanıcıyı IsDeleted=true gönderir
            // (tam snapshot'ta her seferinde), kaldırılan PIN kutuda soft delete edilir. Filtre
            // açıkken ikinci gelişte satır "yok" sanılır, aynı birincil anahtarla INSERT denenir
            // ve transaction'lı kanal aynı sayfada sonsuza dek takılır (bkz. CatalogSnapshotApplier).
            using var softDeleteFilterScope = _dataFilter.Disable<ISoftDelete>();

            // SIRA ÖNEMLİ: şubeler ve roller kullanıcılardan ÖNCE yazılır. Kullanıcı-rol ve
            // kullanıcı-şube atamaları bu satırlara yabancı anahtarla bağlı; ters sırada ilk
            // senkron FK ihlaliyle düşer (testte fiilen düştü).
            if (snapshot.ContainsAuthorizationSet)
            {
                applied += await MirrorOrganizationUnitsAsync(
                    identityDbContext, snapshot.OrganizationUnits, tenantId, cancellationToken);
                applied += await MirrorRolesAsync(identityDbContext, snapshot.Roles, tenantId, cancellationToken);
                applied += await AdoptAuthorizedUserTenantsAsync(
                    identityDbContext, snapshot.AuthorizedUserIds, tenantId, cancellationToken);
            }

            foreach (var user in snapshot.Users)
            {
                applied += await UpsertUserAsync(identityDbContext, user, tenantId, cancellationToken);
                applied += await UpsertPinAsync(user, tenantId, cancellationToken);
            }

            // İzinler ve pasifleştirme kullanıcılardan SONRA: izin kaydının anahtarı kullanıcı
            // kimliğidir ve pasifleştirme yerel kullanıcı satırlarını okur.
            if (snapshot.ContainsAuthorizationSet)
            {
                applied += await MirrorPermissionGrantsAsync(snapshot.PermissionGrants, tenantId, cancellationToken);
                applied += await DeactivateUnauthorizedUsersAsync(
                    identityDbContext, snapshot.AuthorizedUserIds, tenantId, cancellationToken);
            }

            return applied;
        }

        /* ========================================
         * KULLANICI
         * ======================================== */

        private static async Task<int> UpsertUserAsync(
            IIdentityDbContext dbContext,
            IdentityUserSnapshotDto dto,
            Guid? tenantId,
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

                // Merkezde geri alınan silme: IsDeleted SetValues ile düştü, silme izi de kalkmalı.
                if (!user.IsDeleted)
                {
                    user.DeletionTime = null;
                    user.DeleterId = null;
                }
            }

            SyncRoleAssignments(user, dto.RoleIds);
            SyncOrganizationUnitAssignments(user, dto.OrganizationUnitIds);
            AssignUserGraphToTenant(dbContext, user, tenantId);

            return 1;
        }

        /// <summary>
        /// Kullanıcılar delta gelir, AuthorizedUserIds ise her tur tam gelir. Eski sürümün
        /// TenantId=null yazdığı kullanıcı artık deltaya düşmese bile bu liste sayesinde
        /// bulunur ve yerel tenant'a geçirilir.
        /// </summary>
        private async Task<int> AdoptAuthorizedUserTenantsAsync(
            IIdentityDbContext dbContext,
            List<Guid> authorizedUserIds,
            Guid? tenantId,
            CancellationToken cancellationToken)
        {
            if (tenantId == null || authorizedUserIds.Count == 0)
            {
                return 0;
            }

            var legacyUsers = await dbContext.Users
                .Include(user => user.Roles)
                .Include(user => user.OrganizationUnits)
                .Where(user => user.TenantId == null && authorizedUserIds.Contains(user.Id))
                .ToListAsync(cancellationToken);

            foreach (var user in legacyUsers)
            {
                AssignUserGraphToTenant(dbContext, user, tenantId);
                await AdoptPinTenantAsync(user.Id, tenantId, cancellationToken);
            }

            return legacyUsers.Count;
        }

        private static void AssignUserGraphToTenant(
            IIdentityDbContext dbContext,
            IdentityUser user,
            Guid? tenantId)
        {
            EnsureTenantCanBeAdopted(user.TenantId, tenantId, nameof(IdentityUser), user.Id);
            dbContext.Entry(user).Property(nameof(IdentityUser.TenantId)).CurrentValue = tenantId;

            // ABP'nin bağlantı tabloları da IMultiTenant'tır. Eski mirror sürümünün null
            // bıraktığı bağlantılar tenant filtresinde kaybolur; kullanıcı satırı görünse bile
            // rol/şube koleksiyonları boş gelir.
            foreach (var roleAssignment in user.Roles)
            {
                EnsureTenantCanBeAdopted(
                    roleAssignment.TenantId, tenantId, nameof(IdentityUserRole), user.Id);
                dbContext.Entry(roleAssignment)
                    .Property(nameof(IdentityUserRole.TenantId)).CurrentValue = tenantId;
            }

            foreach (var organizationUnitAssignment in user.OrganizationUnits)
            {
                EnsureTenantCanBeAdopted(
                    organizationUnitAssignment.TenantId,
                    tenantId,
                    nameof(IdentityUserOrganizationUnit),
                    user.Id);
                dbContext.Entry(organizationUnitAssignment)
                    .Property(nameof(IdentityUserOrganizationUnit.TenantId)).CurrentValue = tenantId;
            }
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
            Guid? tenantId,
            CancellationToken cancellationToken)
        {
            var existing = await _userPinRepository.FindAsync(dto.Id, cancellationToken: cancellationToken);

            if (dto.PinHash.IsNullOrWhiteSpace())
            {
                if (existing == null || existing.IsDeleted)
                {
                    return 0;
                }

                // Merkezde PIN kaldırılmış; kutuda bırakmak iptal edilmiş bir PIN'le girişe izin
                // vermek olurdu. Silme soft delete'tir: satır aynı kimlikle kalır ve PIN yeniden
                // tanımlanınca aşağıda canlandırılır.
                await _userPinRepository.DeleteAsync(existing, autoSave: false, cancellationToken);
                return 1;
            }

            if (existing == null)
            {
                var created = new UserPin(dto.Id, dto.PinHash!, dto.PinSetAt ?? _clock.Now);
                var pinDbContext = await _userPinRepository.GetDbContextAsync();
                pinDbContext.Entry(created).Property(nameof(UserPin.TenantId)).CurrentValue = tenantId;

                await _userPinRepository.InsertAsync(
                    created,
                    autoSave: false,
                    cancellationToken);
                return 1;
            }

            EnsureTenantCanBeAdopted(existing.TenantId, tenantId, nameof(UserPin), existing.Id);
            var existingPinDbContext = await _userPinRepository.GetDbContextAsync();
            existingPinDbContext.Entry(existing).Property(nameof(UserPin.TenantId)).CurrentValue = tenantId;

            // Kaldırılıp yeniden tanımlanan PIN: silinmiş satır canlandırılır. Hash eşleşse bile
            // "değişmedi" kısa devresine düşmemeli — silinmiş satır eski hash'i taşır ve öyle
            // kalırsa PIN kutuda hiç geri gelmez. Yeni bir tanım olduğu için sayaç da sıfırlanır.
            if (existing.IsDeleted)
            {
                existing.IsDeleted = false;
                existing.DeletionTime = null;
                existing.DeleterId = null;
                existing.ChangeHash(dto.PinHash!, dto.PinSetAt ?? _clock.Now);
                await _userPinRepository.UpdateAsync(existing, autoSave: false, cancellationToken);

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

        private async Task AdoptPinTenantAsync(
            Guid userId,
            Guid? tenantId,
            CancellationToken cancellationToken)
        {
            var pin = await _userPinRepository.FindAsync(userId, cancellationToken: cancellationToken);
            if (pin == null)
            {
                return;
            }

            EnsureTenantCanBeAdopted(pin.TenantId, tenantId, nameof(UserPin), pin.Id);
            var pinDbContext = await _userPinRepository.GetDbContextAsync();
            pinDbContext.Entry(pin).Property(nameof(UserPin.TenantId)).CurrentValue = tenantId;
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
            Guid? tenantId,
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

                EnsureTenantCanBeAdopted(existing?.TenantId, tenantId, nameof(OrganizationUnit), dto.Id);
                var tracked = existing ?? dbContext.OrganizationUnits.Local.Single(x => x.Id == dto.Id);
                dbContext.Entry(tracked).Property(nameof(OrganizationUnit.TenantId)).CurrentValue = tenantId;

                applied++;
            }

            return applied;
        }

        private static async Task<int> MirrorRolesAsync(
            IIdentityDbContext dbContext,
            List<IdentityRoleSnapshotDto> roles,
            Guid? tenantId,
            CancellationToken cancellationToken)
        {
            var applied = 0;
            var incomingIds = roles.Select(r => r.Id).ToList();

            var local = await dbContext.Roles
                .Where(role => role.TenantId == tenantId || (tenantId != null && role.TenantId == null))
                .ToListAsync(cancellationToken);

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

                EnsureTenantCanBeAdopted(existing?.TenantId, tenantId, nameof(IdentityRole), dto.Id);
                var tracked = existing ?? dbContext.Roles.Local.Single(x => x.Id == dto.Id);
                dbContext.Entry(tracked).Property(nameof(IdentityRole.TenantId)).CurrentValue = tenantId;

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
            Guid? tenantId,
            CancellationToken cancellationToken)
        {
            var dbContext = await _permissionDbContextProvider.GetDbContextAsync();
            var applied = 0;

            var incoming = grants
                .Select(g => (g.ProviderName, g.ProviderKey, g.Name))
                .ToHashSet();

            var local = await dbContext.PermissionGrants
                .Where(grant => grant.TenantId == tenantId || (tenantId != null && grant.TenantId == null))
                .ToListAsync(cancellationToken);
            foreach (var stale in local.Where(g =>
                         !incoming.Contains((g.ProviderName, g.ProviderKey, g.Name))))
            {
                dbContext.PermissionGrants.Remove(stale);
                applied++;
            }

            foreach (var dto in grants)
            {
                var key = (dto.ProviderName, dto.ProviderKey, dto.Name);
                var existing = local.FirstOrDefault(g =>
                    (g.ProviderName, g.ProviderKey, g.Name) == key);

                if (existing == null)
                {
                    var created = new PermissionGrant(Guid.NewGuid(), dto.Name, dto.ProviderName, dto.ProviderKey);
                    dbContext.Entry(created).Property(nameof(PermissionGrant.TenantId)).CurrentValue = tenantId;
                    await dbContext.PermissionGrants.AddAsync(created, cancellationToken);
                    applied++;
                }
                else
                {
                    dbContext.Entry(existing).Property(nameof(PermissionGrant.TenantId)).CurrentValue = tenantId;
                }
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
            Guid? tenantId,
            CancellationToken cancellationToken)
        {
            var stale = await dbContext.Users
                .Where(u => (u.TenantId == tenantId || (tenantId != null && u.TenantId == null))
                            && u.IsActive
                            && !authorizedUserIds.Contains(u.Id))
                .ToListAsync(cancellationToken);

            foreach (var user in stale)
            {
                dbContext.Entry(user).Property(nameof(IdentityUser.IsActive)).CurrentValue = false;
            }

            return stale.Count;
        }

        private static void EnsureTenantCanBeAdopted(
            Guid? existingTenantId,
            Guid? targetTenantId,
            string entityName,
            Guid entityId)
        {
            if (existingTenantId != null && existingTenantId != targetTenantId)
            {
                throw new InvalidOperationException(
                    $"{entityName} '{entityId}' başka bir tenant'a ait; BranchBox kimlik mirror'u satırı devralamaz.");
            }
        }
    }
}
