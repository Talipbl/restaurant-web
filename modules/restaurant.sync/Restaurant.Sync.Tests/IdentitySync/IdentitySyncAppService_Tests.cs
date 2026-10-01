using Restaurant.Devices.Services;
using Restaurant.Shared.Entities;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Services;
using Shouldly;
using System;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;
using Xunit;

namespace Restaurant.Sync.Tests.IdentitySync;

/// <summary>
/// bkz. REST-297 - kimlik anlık görüntüsünün SUNUCU ucu.
///
/// Bu kanalın kataloğa göre ayırt edici riski sızıntıdır: yanlış kapsam, başka şubenin (hatta
/// başka kiracının) kullanıcı listesini ve PIN hash'lerini bir şube ağına indirir. Testlerin
/// ağırlığı bu yüzden kapsamda.
/// </summary>
public class IdentitySyncAppService_Tests : SyncIntegrationTestBase
{
    private readonly IIdentitySyncAppService _sync;
    private readonly BranchBoxManager _boxManager;
    private readonly IRepository<IdentityUser, Guid> _userRepository;
    private readonly IRepository<IdentityRole, Guid> _roleRepository;
    private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
    private readonly IRepository<PermissionGrant, Guid> _permissionGrantRepository;
    private readonly IRepository<UserPin, Guid> _userPinRepository;

    public IdentitySyncAppService_Tests()
    {
        _sync = GetRequiredService<IIdentitySyncAppService>();
        _boxManager = GetRequiredService<BranchBoxManager>();
        _userRepository = GetRequiredService<IRepository<IdentityUser, Guid>>();
        _roleRepository = GetRequiredService<IRepository<IdentityRole, Guid>>();
        _organizationUnitRepository = GetRequiredService<IRepository<OrganizationUnit, Guid>>();
        _permissionGrantRepository = GetRequiredService<IRepository<PermissionGrant, Guid>>();
        _userPinRepository = GetRequiredService<IRepository<UserPin, Guid>>();
    }

    /* ========================================
     * KİMLİK
     * ======================================== */

    /// <summary>
    /// Tanınmayan kutu istisna ALMAZ; katalogla aynı sözleşme. Kutu "ulaşamıyorum" ile
    /// "tanınmıyorum" durumlarını ayırt edebilmelidir.
    /// </summary>
    [Fact]
    public async Task Should_Reject_Unknown_Box_Without_Throwing()
    {
        var result = await _sync.GetIdentityAsync(new IdentitySyncRequestDto
        {
            BoxId = Guid.NewGuid(),
            Credential = "yok"
        });

        result.Accepted.ShouldBeFalse();
        result.IsRevoked.ShouldBeFalse();
        result.Users.ShouldBeEmpty();
        result.PermissionGrants.ShouldBeEmpty();
    }

    [Fact]
    public async Task Should_Reject_Wrong_Credential()
    {
        var branchId = await CreateBranchAsync("Şube A");
        var (boxId, _) = await ProvisionBoxAsync(branchId);

        var result = await _sync.GetIdentityAsync(new IdentitySyncRequestDto
        {
            BoxId = boxId,
            Credential = "yanlış-sır"
        });

        result.Accepted.ShouldBeFalse();
        result.Users.ShouldBeEmpty();
    }

    /* ========================================
     * KAPSAM (asıl mesele)
     * ======================================== */

    /// <summary>
    /// Başka şubenin kullanıcısı kutuya İNMEZ. Bu testin kaybı somut: bir şube ağındaki kutu,
    /// tüm zincirin kullanıcı listesini ve PIN hash'lerini taşıyor olurdu.
    /// </summary>
    [Fact]
    public async Task Should_Not_Leak_Users_Of_Other_Branches()
    {
        var branchId = await CreateBranchAsync("Şube A");
        var otherBranchId = await CreateBranchAsync("Şube B");

        var mine = await CreateUserAsync("kasiyer1", branchId);
        var theirs = await CreateUserAsync("kasiyer2", otherBranchId);

        var snapshot = await FetchAsync(branchId);

        snapshot.Users.Select(u => u.Id).ShouldContain(mine);
        snapshot.Users.Select(u => u.Id).ShouldNotContain(theirs);
    }

    /// <summary>
    /// Üst şubeye (bölgeye) atanmış kullanıcı, alttaki şubenin kutusunda giriş yapabilmelidir.
    /// Bulutta erişim aşağı doğru genişler; kutunun sorusu bunun tersidir ve yalnız kendi
    /// kimliğine bakılsaydı bölge müdürü şubede giriş yapamazdı.
    /// </summary>
    [Fact]
    public async Task Should_Include_Users_Assigned_To_Ancestor_Branch()
    {
        var regionId = await CreateBranchAsync("Bölge");
        var branchId = await CreateBranchAsync("Bölgenin Şubesi", parentId: regionId);

        var regionManager = await CreateUserAsync("bolge-muduru", regionId);

        var snapshot = await FetchAsync(branchId);

        snapshot.Users.Select(u => u.Id).ShouldContain(regionManager);
    }

    /// <summary>
    /// Bir kullanıcı hedef şubenin yanında ilgisiz başka bir şubeye de atanmış olabilir.
    /// Kullanıcı hedef kutuya inmeli, fakat ilgisiz atama inmemelidir; aksi hâlde snapshot'ta
    /// karşılığı bulunmayan OrganizationUnitId kutuda kullanıcı-şube FK ihlali üretir.
    /// </summary>
    [Fact]
    public async Task Should_Filter_User_Organization_Unit_Assignments_To_Box_Scope()
    {
        var branchId = await CreateBranchAsync("Şube A");
        var otherBranchId = await CreateBranchAsync("Şube B");
        var userId = await CreateUserAsync("coklu-subeli", branchId);

        await WithUnitOfWorkAsync(async () =>
        {
            var user = await _userRepository.GetAsync(userId);
            user.AddOrganizationUnit(otherBranchId);
            await _userRepository.UpdateAsync(user);
        });

        var snapshot = await FetchAsync(branchId);
        var userSnapshot = snapshot.Users.Single(u => u.Id == userId);

        snapshot.OrganizationUnits.Select(o => o.Id).ShouldContain(branchId);
        snapshot.OrganizationUnits.Select(o => o.Id).ShouldNotContain(otherBranchId);
        userSnapshot.OrganizationUnitIds.ShouldContain(branchId);
        userSnapshot.OrganizationUnitIds.ShouldNotContain(otherBranchId);
    }

    /* ========================================
     * İÇERİK
     * ======================================== */

    /// <summary>
    /// PIN hash'i kullanıcıyla birlikte iner; parola hash'i İNMEZ. İkincisi ADR kararıdır:
    /// çalınan kutu parola doğrulama materyali taşımamalıdır. Sözleşmede böyle bir alanın
    /// bulunmadığı da doğrulanıyor — ileride eklenirse bu test düşer.
    /// </summary>
    [Fact]
    public async Task Should_Carry_Pin_Hash_But_Never_Password_Hash()
    {
        var branchId = await CreateBranchAsync("Şube D");
        var userId = await CreateUserAsync("pinli", branchId);

        await WithUnitOfWorkAsync(async () =>
        {
            await _userPinRepository.InsertAsync(new UserPin(userId, "HASH-1234", DateTime.UtcNow));
        });

        var snapshot = await FetchAsync(branchId);

        var user = snapshot.Users.Single(u => u.Id == userId);
        user.PinHash.ShouldBe("HASH-1234");

        typeof(IdentityUserSnapshotDto)
            .GetProperty("PasswordHash")
            .ShouldBeNull();
    }

    /// <summary>
    /// Snapshot soft delete filtresi KAPALI üretilir (silinmiş kullanıcı <c>IsDeleted=true</c> ile
    /// gitmeli). Silinmiş PIN ise "PIN yok" olarak gitmeli; hash'i taşınırsa bulutta kaldırılan
    /// PIN kutuda aktif kalır ve girişe izin verir.
    /// </summary>
    [Fact]
    public async Task Should_Not_Carry_Hash_Of_Deleted_Pin()
    {
        var branchId = await CreateBranchAsync("Şube E");
        var userId = await CreateUserAsync("pinsiz", branchId);

        await WithUnitOfWorkAsync(async () =>
        {
            await _userPinRepository.InsertAsync(new UserPin(userId, "HASH-SILINEN", DateTime.UtcNow));
        });

        await WithUnitOfWorkAsync(async () =>
        {
            await _userPinRepository.DeleteAsync(userId);
        });

        var snapshot = await FetchAsync(branchId);

        var user = snapshot.Users.Single(u => u.Id == userId);
        user.PinHash.ShouldBeNull();
        user.PinSetAt.ShouldBeNull();
    }

    /// <summary>
    /// Rol ve izin kayıtları her turda BÜTÜN gelir. Delta olsaydı sessizce yanlış çalışırdı:
    /// <c>PermissionGrant</c>'te denetim alanı yok, <c>IdentityRole</c>'da değişiklik damgası
    /// yok — geri alınan bir izin kutuda sonsuza dek yaşardı.
    /// </summary>
    [Fact]
    public async Task Should_Always_Carry_Full_Role_And_Permission_Set()
    {
        var branchId = await CreateBranchAsync("Şube E");
        var roleId = await CreateRoleAsync("kasiyer");
        await CreateUserAsync("izinli", branchId, roleId);

        await WithUnitOfWorkAsync(async () =>
        {
            await _permissionGrantRepository.InsertAsync(new PermissionGrant(
                Guid.NewGuid(),
                "Order.Create",
                RolePermissionValueProvider.ProviderName,
                "kasiyer"));
        });

        // İlk tur tam, ikinci tur delta: ikisinde de yetki kümesi dolu gelmeli.
        var box = await ProvisionBoxAsync(branchId);
        var full = await FetchWithBoxAsync(box);
        var delta = await FetchWithBoxAsync(box, full.Version);

        full.ContainsAuthorizationSet.ShouldBeTrue();
        full.Roles.Select(r => r.Id).ShouldContain(roleId);
        full.PermissionGrants.ShouldContain(g => g.Name == "Order.Create");

        delta.IsFullSnapshot.ShouldBeFalse();
        delta.ContainsAuthorizationSet.ShouldBeTrue();
        delta.Roles.Select(r => r.Id).ShouldContain(roleId);
        delta.PermissionGrants.ShouldContain(g => g.Name == "Order.Create");
    }

    /// <summary>
    /// Yetkili kullanıcı listesi de her turda bütün gelir. Delta bu soruya cevap veremez:
    /// kullanıcı şubeden çıkarıldığında kaydı silinmez, yalnızca kapsam sorgusuyla eşleşmez
    /// olur — yani delta'da hiç görünmez.
    ///
    /// Not: delta turunda <c>Users</c>'ın boş olması BEKLENMEZ. Sunucu <c>since</c> damgasını
    /// bir örtüşme penceresi kadar geriye alıyor (saat kayması ve aynı tick'teki yazımlar için);
    /// az önce yazılmış kullanıcı bu pencereye düşer ve tekrar gelir. Upsert idempotent olduğu
    /// için bu zararsızdır.
    /// </summary>
    [Fact]
    public async Task Should_Carry_Authorized_User_Ids_In_Delta_Round()
    {
        var branchId = await CreateBranchAsync("Şube F");
        var userId = await CreateUserAsync("sabit", branchId);

        var box = await ProvisionBoxAsync(branchId);
        var full = await FetchWithBoxAsync(box);
        var delta = await FetchWithBoxAsync(box, full.Version);

        delta.IsFullSnapshot.ShouldBeFalse();
        delta.AuthorizedUserIds.ShouldContain(userId);
    }

    /* ========================================
     * KURULUM YARDIMCILARI
     * ======================================== */

    /// <summary>
    /// Şubeye bir kutu provizyonlar ve snapshot çeker.
    ///
    /// Aynı şube için İKİNCİ kez çağrılamaz: bir şubede yalnız bir aktif kutu olabilir
    /// (<c>BranchBoxManager.CreateAsync</c> ikincisini reddeder). Delta doğrulayan testler bu
    /// yüzden kutuyu bir kez kurup <see cref="FetchWithBoxAsync"/> ile iki tur çeker.
    /// </summary>
    private async Task<IdentitySnapshotDto> FetchAsync(Guid branchId, DateTime? since = null)
    {
        var box = await ProvisionBoxAsync(branchId);

        return await FetchWithBoxAsync(box, since);
    }

    private Task<IdentitySnapshotDto> FetchWithBoxAsync(
        (Guid BoxId, string Credential) box,
        DateTime? since = null)
    {
        return _sync.GetIdentityAsync(new IdentitySyncRequestDto
        {
            BoxId = box.BoxId,
            Credential = box.Credential,
            Since = since
        });
    }

    private async Task<(Guid BoxId, string Credential)> ProvisionBoxAsync(Guid organizationUnitId)
    {
        var boxId = Guid.Empty;
        var credential = string.Empty;

        await WithUnitOfWorkAsync(async () =>
        {
            var box = await _boxManager.CreateAsync(organizationUnitId, $"Kutu {Guid.NewGuid():N}");
            var token = await _boxManager.IssueEnrollmentTokenAsync(box.Id);
            var (enrolled, secret) = await _boxManager.EnrollAsync(box.Id, token);

            boxId = enrolled.Id;
            credential = secret;
        });

        return (boxId, credential);
    }

    /// <summary>
    /// Şube, ABP'nin kendi yöneticisiyle kurulur. <c>Code</c> alanının setter'ı iç erişimlidir ve
    /// elle yazılamaz; zaten yazılmamalı da — kapsam çözümlemesi bu kodun ABP'nin ürettiği
    /// biçimde ("00001", "00001.00002") olduğunu varsayıyor, testin uydurduğu bir kod bu
    /// varsayımı doğrulamak yerine gizlerdi.
    /// </summary>
    private async Task<Guid> CreateBranchAsync(string displayName, Guid? parentId = null)
    {
        var id = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            var manager = GetRequiredService<OrganizationUnitManager>();

            await manager.CreateAsync(new OrganizationUnit(id, displayName, parentId, tenantId: null));
        });

        return id;
    }

    private async Task<Guid> CreateUserAsync(string userName, Guid branchId, Guid? roleId = null)
    {
        var id = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            var user = new IdentityUser(id, $"{userName}-{id:N}", $"{userName}-{id:N}@test.local");
            user.AddOrganizationUnit(branchId);

            if (roleId.HasValue)
            {
                user.AddRole(roleId.Value);
            }

            await _userRepository.InsertAsync(user);
        });

        return id;
    }

    private async Task<Guid> CreateRoleAsync(string name)
    {
        var id = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _roleRepository.InsertAsync(new IdentityRole(id, name));
        });

        return id;
    }
}
