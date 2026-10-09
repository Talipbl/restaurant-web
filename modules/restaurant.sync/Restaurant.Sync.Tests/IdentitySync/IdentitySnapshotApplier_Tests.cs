using Restaurant.Shared.Entities;
using Restaurant.Shared.Permissions;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Runtime;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.PermissionManagement;
using Xunit;

namespace Restaurant.Sync.Tests.IdentitySync;

/// <summary>
/// Kimlik snapshot'ının KUTU ucu.
///
/// Buradaki asıl mesele silme yayılımı: merkezde geri alınan bir izin ya da şubeden çıkarılan
/// bir kullanıcı kutuya "yok" olarak ulaşmak zorunda. Ulaşmazsa iptal işlemi sessizce etkisiz
/// kalır ve bu ancak sahada fark edilir.
/// </summary>
public class IdentitySnapshotApplier_Tests : SyncIntegrationTestBase
{
    private readonly IIdentitySnapshotApplier _applier;
    private readonly IRepository<IdentityUser, Guid> _userRepository;
    private readonly IRepository<IdentityRole, Guid> _roleRepository;
    private readonly IRepository<PermissionGrant, Guid> _permissionGrantRepository;
    private readonly IRepository<UserPin, Guid> _userPinRepository;

    public IdentitySnapshotApplier_Tests()
    {
        _applier = GetRequiredService<IIdentitySnapshotApplier>();
        _userRepository = GetRequiredService<IRepository<IdentityUser, Guid>>();
        _roleRepository = GetRequiredService<IRepository<IdentityRole, Guid>>();
        _permissionGrantRepository = GetRequiredService<IRepository<PermissionGrant, Guid>>();
        _userPinRepository = GetRequiredService<IRepository<UserPin, Guid>>();
    }

    /* ========================================
     * KULLANICI
     * ======================================== */

    [Fact]
    public async Task Should_Create_User_With_Roles_And_Branches()
    {
        var userId = Guid.NewGuid();
        var roleId = Guid.NewGuid();
        var branchId = Guid.NewGuid();

        // Rol ve şube satırları AYNI snapshot'ta gelir; atamalar onlara yabancı anahtarla bağlı.
        await ApplyAsync(new IdentitySnapshotDto
        {
            Accepted = true,
            ContainsAuthorizationSet = true,
            Roles = { NewRole(roleId) },
            OrganizationUnits = { NewBranch(branchId) },
            Users = { NewUser(userId, "kasiyer", roleIds: new List<Guid> { roleId },
                organizationUnitIds: new List<Guid> { branchId }) }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var user = await _userRepository.GetAsync(userId);

            user.UserName.ShouldBe("kasiyer");
            user.IsInRole(roleId).ShouldBeTrue();
            user.IsInOrganizationUnit(branchId).ShouldBeTrue();

            // Parola materyali kutuya HİÇ inmez; kutuda parolayla giriş çalışmaz.
            user.PasswordHash.ShouldBeNull();
        });
    }

    /// <summary>
    /// Eski kutu sürümü kimlik satırlarını TenantId=null yazmış olabilir. Aynı snapshot tenant
    /// bağlamında tekrar geldiğinde satırlar görünmez sayılıp aynı PK ile eklenmemeli; mevcut
    /// satırlar kutunun yapılandırılmış tenant'ına geçirilmelidir.
    /// </summary>
    [Fact]
    public async Task Should_Adopt_Preexisting_Host_Scoped_Identity_Rows_For_Configured_Tenant()
    {
        var tenantId = Guid.NewGuid();
        var branchId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var snapshot = new IdentitySnapshotDto
        {
            Accepted = true,
            ContainsAuthorizationSet = true,
            OrganizationUnits = { NewBranch(branchId) },
            Users = { NewUser(userId, "tenantli-admin",
                organizationUnitIds: new List<Guid> { branchId }) }
        };

        await ApplyAsync(snapshot);

        var currentTenant = GetRequiredService<ICurrentTenant>();
        var delta = new IdentitySnapshotDto
        {
            Accepted = true,
            ContainsAuthorizationSet = true,
            OrganizationUnits = { NewBranch(branchId) },
            AuthorizedUserIds = { userId }
        };

        using (currentTenant.Change(tenantId))
        {
            // Kullanıcı detayı delta'da yeniden gelmese de tam AuthorizedUserIds kümesi,
            // eski TenantId=null satırının onarılması için yeterli olmalıdır.
            await ApplyAsync(delta);

            await WithUnitOfWorkAsync(async () =>
            {
                var user = await _userRepository.FindAsync(userId);

                user.ShouldNotBeNull();
                user.TenantId.ShouldBe(tenantId);
                user.IsInOrganizationUnit(branchId).ShouldBeTrue();
            });
        }
    }

    /// <summary>
    /// Merkezde rolü alınan kullanıcının rolü kutuda da düşmeli; yoksa yetki geri alınmış olmaz.
    /// </summary>
    [Fact]
    public async Task Should_Remove_Role_Assignment_That_Disappeared()
    {
        var userId = Guid.NewGuid();
        var roleId = Guid.NewGuid();

        await ApplyAsync(new IdentitySnapshotDto
        {
            Accepted = true,
            ContainsAuthorizationSet = true,
            Roles = { NewRole(roleId) },
            Users = { NewUser(userId, "roller", roleIds: new List<Guid> { roleId }) }
        });

        // Rol hâlâ var, kullanıcının ataması kalktı.
        await ApplyAsync(new IdentitySnapshotDto
        {
            Accepted = true,
            ContainsAuthorizationSet = true,
            Roles = { NewRole(roleId) },
            Users = { NewUser(userId, "roller") }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var user = await _userRepository.GetAsync(userId);

            user.IsInRole(roleId).ShouldBeFalse();
        });
    }

    /* ========================================
     * PIN
     * ======================================== */

    [Fact]
    public async Task Should_Write_And_Remove_Pin()
    {
        var userId = Guid.NewGuid();

        await ApplyAsync(new IdentitySnapshotDto
        {
            Accepted = true,
            Users = { NewUser(userId, "pinli", pinHash: "HASH-1") }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var pin = await _userPinRepository.FindAsync(userId);
            pin.ShouldNotBeNull();
            pin!.PinHash.ShouldBe("HASH-1");
        });

        // Merkezde PIN kaldırıldı: kutuda bırakmak iptal edilmiş bir PIN'le girişe izin vermek olurdu.
        await ApplyAsync(new IdentitySnapshotDto
        {
            Accepted = true,
            Users = { NewUser(userId, "pinli") }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            (await _userPinRepository.FindAsync(userId)).ShouldBeNull();
        });
    }

    /// <summary>
    /// Hash değişmediyse PIN kaydına DOKUNULMAZ. Her turda yeniden yazılsaydı
    /// <c>ChangeHash</c> başarısız deneme sayacını sıfırlar ve kutudaki PIN kilidi senkron
    /// aralığında kendiliğinden açılırdı — deneme sınırı fiilen kalkardı.
    /// </summary>
    [Fact]
    public async Task Unchanged_Pin_Should_Preserve_Failed_Attempts()
    {
        var userId = Guid.NewGuid();

        await ApplyAsync(new IdentitySnapshotDto
        {
            Accepted = true,
            Users = { NewUser(userId, "kilitli", pinHash: "HASH-1") }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var pin = await _userPinRepository.GetAsync(userId);
            pin.RecordFailedAttempt(DateTime.UtcNow);
            await _userPinRepository.UpdateAsync(pin);
        });

        await ApplyAsync(new IdentitySnapshotDto
        {
            Accepted = true,
            Users = { NewUser(userId, "kilitli", pinHash: "HASH-1") }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var pin = await _userPinRepository.GetAsync(userId);
            pin.FailedAttemptCount.ShouldBe(1);
        });
    }

    /// <summary>
    /// Kaldırılan PIN kutuda SOFT delete edilir; satır aynı kimlikle (<c>Id == UserId</c>) durur.
    /// PIN yeniden tanımlandığında uygulayıcı silinmiş satırı görmezse aynı birincil anahtarla
    /// eklemeye çalışır, tur düşer ve transaction'lı kanal aynı sayfayı sonsuza dek yeniden dener
    /// (katalogdaki silinmiş barkod hatasının kimlik karşılığı).
    ///
    /// Her uygulama AYRI iş biriminde: aynı iş biriminde change tracker satırı bulur ve hata gizlenir.
    /// </summary>
    [Fact]
    public async Task Reassigned_Pin_After_Removal_Should_Restore_Row_Not_Insert()
    {
        var userId = Guid.NewGuid();

        await ApplyAsync(new IdentitySnapshotDto { Accepted = true, Users = { NewUser(userId, "geri", pinHash: "HASH-1") } });
        await ApplyAsync(new IdentitySnapshotDto { Accepted = true, Users = { NewUser(userId, "geri") } });

        // Kaldırılmış PIN'e yeniden "kaldır" gelmesi (tam snapshot) satırı tekrar silmeye çalışmamalı.
        await ApplyAsync(new IdentitySnapshotDto { Accepted = true, Users = { NewUser(userId, "geri") } });

        // Aynı hash'le geri gelmesi de satırı canlandırmalı: silinmiş satır eski hash'i taşıyor
        // ve "hash değişmedi" kısa devresi onu silinmiş bırakırdı.
        await ApplyAsync(new IdentitySnapshotDto { Accepted = true, Users = { NewUser(userId, "geri", pinHash: "HASH-1") } });

        await WithUnitOfWorkAsync(async () =>
        {
            var pin = await _userPinRepository.FindAsync(userId);
            pin.ShouldNotBeNull();
            pin!.PinHash.ShouldBe("HASH-1");
            pin.IsDeleted.ShouldBeFalse();
        });

        await ApplyAsync(new IdentitySnapshotDto { Accepted = true, Users = { NewUser(userId, "geri") } });
        await ApplyAsync(new IdentitySnapshotDto { Accepted = true, Users = { NewUser(userId, "geri", pinHash: "HASH-2") } });

        await WithUnitOfWorkAsync(async () =>
        {
            var pin = await _userPinRepository.FindAsync(userId);
            pin.ShouldNotBeNull();
            pin!.PinHash.ShouldBe("HASH-2");
        });
    }

    /// <summary>
    /// Bulut silinmiş kullanıcıyı <c>IsDeleted=true</c> ile gönderir ve tam snapshot'ta her
    /// seferinde yeniden gönderir. Kutu onu soft delete olarak saklar; ikinci gelişte göremezse
    /// aynı kimlikle eklemeye çalışır. Merkezde geri alınan silme de aynı yoldan geçer.
    /// </summary>
    [Fact]
    public async Task Reapplying_A_Deleted_User_Should_Update_Not_Insert()
    {
        var userId = Guid.NewGuid();
        var deleted = NewUser(userId, "silinen", pinHash: "HASH-1");
        deleted.IsDeleted = true;

        await ApplyAsync(new IdentitySnapshotDto { Accepted = true, Users = { NewUser(userId, "silinen", pinHash: "HASH-1") } });
        await ApplyAsync(new IdentitySnapshotDto { Accepted = true, Users = { deleted } });
        await ApplyAsync(new IdentitySnapshotDto { Accepted = true, Users = { deleted } });

        await WithUnitOfWorkAsync(async () =>
        {
            (await _userRepository.FindAsync(userId)).ShouldBeNull();
        });

        // Merkezde silme geri alındı.
        await ApplyAsync(new IdentitySnapshotDto { Accepted = true, Users = { NewUser(userId, "silinen", pinHash: "HASH-1") } });

        await WithUnitOfWorkAsync(async () =>
        {
            var user = await _userRepository.FindAsync(userId);
            user.ShouldNotBeNull();
            user!.IsDeleted.ShouldBeFalse();
        });
    }

    /* ========================================
     * YETKİ KÜMESİ AYNALAMA
     * ======================================== */

    /// <summary>
    /// Merkezde silinen rol kutuda da silinir. <c>IdentityRole</c> soft delete DEĞİLDİR;
    /// "silindi" diye işaretlenecek bir alanı yok, satır kalkmalı.
    /// </summary>
    [Fact]
    public async Task Should_Delete_Role_Missing_From_Authorization_Set()
    {
        var keptId = Guid.NewGuid();
        var staleId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _roleRepository.InsertAsync(new IdentityRole(staleId, $"eski-{staleId:N}"));
        });

        await ApplyAsync(new IdentitySnapshotDto
        {
            Accepted = true,
            ContainsAuthorizationSet = true,
            Roles = { new IdentityRoleSnapshotDto { Id = keptId, Name = $"kalan-{keptId:N}", NormalizedName = $"KALAN-{keptId:N}" } }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            (await _roleRepository.FindAsync(staleId)).ShouldBeNull();
            (await _roleRepository.FindAsync(keptId)).ShouldNotBeNull();
        });
    }

    /// <summary>
    /// Merkezde geri alınan izin kutuda da düşer. Bu, kanalın var oluş sebebi: izin kaydında
    /// denetim alanı olmadığı için delta ile öğrenilemez, ancak aynalamayla öğrenilir.
    /// </summary>
    [Fact]
    public async Task Should_Delete_Permission_Grant_Missing_From_Authorization_Set()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            await _permissionGrantRepository.InsertAsync(new PermissionGrant(
                Guid.NewGuid(), "Order.Delete", RolePermissionValueProvider.ProviderName, "kasiyer"));
        });

        await ApplyAsync(new IdentitySnapshotDto
        {
            Accepted = true,
            ContainsAuthorizationSet = true,
            PermissionGrants =
            {
                new PermissionGrantSnapshotDto
                {
                    Name = "Order.Create",
                    ProviderName = RolePermissionValueProvider.ProviderName,
                    ProviderKey = "kasiyer"
                }
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var grants = await _permissionGrantRepository.GetListAsync();

            grants.ShouldContain(g => g.Name == "Order.Create");
            grants.ShouldNotContain(g => g.Name == "Order.Delete");
        });
    }

    // İzin kutuya inmezse kutuda çalışan müdür yönetim ekranlarına giremez.
    [Fact]
    public async Task Should_Mirror_Management_Workspace_Grant_To_The_Box()
    {
        await ApplyAsync(new IdentitySnapshotDto
        {
            Accepted = true,
            ContainsAuthorizationSet = true,
            PermissionGrants =
            {
                new PermissionGrantSnapshotDto
                {
                    Name = SharedPermissions.Workspaces.Management,
                    ProviderName = RolePermissionValueProvider.ProviderName,
                    ProviderKey = "Müdür"
                }
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var grants = await _permissionGrantRepository.GetListAsync();

            grants.ShouldContain(g =>
                g.Name == SharedPermissions.Workspaces.Management &&
                g.ProviderName == RolePermissionValueProvider.ProviderName &&
                g.ProviderKey == "Müdür");
        });
    }

    /// <summary>
    /// Şubeden çıkarılan kullanıcı PASİFLEŞTİRİLİR, silinmez: kutuda o kullanıcının açtığı iş
    /// günü, kasa oturumu ve siparişler duruyor olabilir ve denetim izi kırılmamalı.
    /// </summary>
    [Fact]
    public async Task Should_Deactivate_User_Missing_From_Authorized_List_Without_Deleting()
    {
        var keptId = Guid.NewGuid();
        var removedId = Guid.NewGuid();

        await ApplyAsync(new IdentitySnapshotDto
        {
            Accepted = true,
            Users = { NewUser(keptId, "kalan"), NewUser(removedId, "cikarilan") }
        });

        await ApplyAsync(new IdentitySnapshotDto
        {
            Accepted = true,
            ContainsAuthorizationSet = true,
            AuthorizedUserIds = { keptId }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            (await _userRepository.GetAsync(removedId)).IsActive.ShouldBeFalse();
            (await _userRepository.GetAsync(keptId)).IsActive.ShouldBeTrue();
        });
    }

    /// <summary>
    /// <c>ContainsAuthorizationSet=false</c> gelen bir yanıtta yerel yetki kümesine DOKUNULMAZ.
    ///
    /// Sunucu her kabul edilen yanıtta bu kümeyi doldurur, yani bayrak pratikte hep
    /// true. Yine de savunma burada duruyor: boş bir kümeyi "aynalanacak liste" sanmak, tek bir
    /// eksik alan yüzünden şubedeki bütün rolleri ve izinleri silmek demektir.
    /// </summary>
    [Fact]
    public async Task Response_Without_Authorization_Set_Should_Not_Touch_It()
    {
        var roleId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _roleRepository.InsertAsync(new IdentityRole(roleId, $"dokunulmaz-{roleId:N}"));
        });

        await ApplyAsync(new IdentitySnapshotDto
        {
            Accepted = true,
            HasMore = true,
            ContainsAuthorizationSet = false,
            Users = { NewUser(Guid.NewGuid(), "sayfa1") }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            (await _roleRepository.FindAsync(roleId)).ShouldNotBeNull();
        });
    }

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    private async Task ApplyAsync(IdentitySnapshotDto snapshot)
    {
        await WithUnitOfWorkAsync(async () =>
        {
            await _applier.ApplyAsync(snapshot);
        });
    }

    private static IdentityRoleSnapshotDto NewRole(Guid id)
    {
        return new IdentityRoleSnapshotDto
        {
            Id = id,
            Name = $"rol-{id:N}",
            NormalizedName = $"ROL-{id:N}".ToUpperInvariant()
        };
    }

    private static OrganizationUnitSnapshotDto NewBranch(Guid id)
    {
        return new OrganizationUnitSnapshotDto
        {
            Id = id,
            Code = id.ToString("N")[..5],
            DisplayName = $"Şube {id:N}"
        };
    }

    private static IdentityUserSnapshotDto NewUser(
        Guid id,
        string userName,
        List<Guid>? roleIds = null,
        List<Guid>? organizationUnitIds = null,
        string? pinHash = null)
    {
        return new IdentityUserSnapshotDto
        {
            Id = id,
            UserName = userName,
            NormalizedUserName = userName.ToUpperInvariant(),
            Email = $"{userName}@test.local",
            NormalizedEmail = $"{userName}@TEST.LOCAL".ToUpperInvariant(),
            IsActive = true,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            RoleIds = roleIds ?? new List<Guid>(),
            OrganizationUnitIds = organizationUnitIds ?? new List<Guid>(),
            PinHash = pinHash
        };
    }
}
