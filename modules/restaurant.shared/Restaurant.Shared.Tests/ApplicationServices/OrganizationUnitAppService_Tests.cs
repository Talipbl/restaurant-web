using System;
using System.Linq;
using System.Threading.Tasks;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Features;
using Restaurant.Shared.Samples;
using Restaurant.Shared.Samples.Dtos;
using Restaurant.Shared.Tests.Fakes;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Features;
using Volo.Abp.Identity;
using Xunit;

namespace Restaurant.Shared.Tests.ApplicationServices;

public class OrganizationUnitAppService_Tests : SharedIntegrationTestBase
{
    private readonly IOrganizationUnitAppService _organizationUnitAppService;
    private readonly IOrganizationUnitRepository _organizationUnitRepository;
    private readonly IIdentityUserRepository _userRepository;
    private readonly FakeFeatureChecker _featureChecker;

    public OrganizationUnitAppService_Tests()
    {
        _organizationUnitAppService = GetRequiredService<IOrganizationUnitAppService>();
        _organizationUnitRepository = GetRequiredService<IOrganizationUnitRepository>();
        _userRepository = GetRequiredService<IIdentityUserRepository>();
        _featureChecker = (FakeFeatureChecker)GetRequiredService<IFeatureChecker>();
    }

    /// <summary>bkz. REST-265 kabul kriteri "yeni kayıt oluşturma kotayı aşıyorsa reddediliyor" +
    /// "mevcut kayıtlar etkilenmiyor - silinmiyor, engellenmiyor".</summary>
    [Fact]
    public async Task CreateAsync_Should_Throw_QuotaExceeded_When_MaxOrganizationUnits_Reached()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            // bkz. Shared.Tests'in paylaşılan named in-memory SQLite'ı - başka testlerden kalan
            // OU'lar olabilir; sınırı MEVCUT sayıya GÖRELİ kur ("bir tane daha ekle, izin ver;
            // ondan sonrakini reddet") ki test veri sırasından BAĞIMSIZ olsun.
            var baselineCount = (int)await _organizationUnitRepository.GetCountAsync();
            _featureChecker.SetQuota(QuotaFeatures.MaxOrganizationUnits, baselineCount + 1);
            try
            {
                var first = await _organizationUnitAppService.CreateAsync(new CreateOrganizationUnitDto
                {
                    DisplayName = "Şube Kota Testi 1"
                });
                first.ShouldNotBeNull();

                var exception = await Should.ThrowAsync<BusinessException>(() => _organizationUnitAppService.CreateAsync(new CreateOrganizationUnitDto
                {
                    DisplayName = "Şube Kota Testi 2"
                }));

                exception.Code.ShouldBe(SharedErrorCodes.QuotaExceeded);
                exception.Data["CurrentCount"].ShouldBe(baselineCount + 1);
                exception.Data["Limit"].ShouldBe(baselineCount + 1);

                // bkz. REST-265 kabul kriteri "mevcut kayıtlar etkilenmiyor" - ilk şube reddedilen
                // ikinci denemeden SONRA da hâlâ okunabilir olmalı.
                var stillThere = await _organizationUnitRepository.GetAsync(first.Id);
                stillThere.ShouldNotBeNull();
            }
            finally
            {
                _featureChecker.SetQuota(QuotaFeatures.MaxOrganizationUnits, QuotaFeatures.Unlimited);
            }
        });
    }

    #region Create

    [Fact]
    public async Task Should_Create_Root_OrganizationUnit()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var dto = await _organizationUnitAppService.CreateAsync(new CreateOrganizationUnitDto
            {
                DisplayName = "Merkez Şube",
                ParentId = null
            });

            dto.ShouldNotBeNull();
            dto.Id.ShouldNotBe(Guid.Empty);
            dto.DisplayName.ShouldBe("Merkez Şube");
            dto.ParentId.ShouldBeNull();
        });
    }

    /// <summary>
    /// CreateOrganizationUnitDto.ParentId, Guid? olmasına rağmen "= Guid.Empty" ile varsayılan
    /// değere sahip (null değil). Bir client parentId alanını hiç göndermezse (kök seviye OU
    /// oluşturma niyetiyle), System.Text.Json bu property'yi C#'ın kendi varsayılanında (Guid.Empty)
    /// bırakır - null'a değil. CustomOrganizationUnitManager.CreateAsync bu durumda Guid.Empty'yi
    /// GERÇEK bir parent ID olarak yorumlayıp onu bulmaya çalışır ve EntityNotFoundException fırlatır.
    /// Bu test şu anki kodda BAŞARISIZ olması beklenir.
    /// </summary>
    [Fact]
    public async Task Should_Create_Root_OrganizationUnit_When_ParentId_Not_Explicitly_Set()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Record.ExceptionAsync(async () =>
            {
                await _organizationUnitAppService.CreateAsync(new CreateOrganizationUnitDto
                {
                    DisplayName = "Parentsiz Şube"
                });
            });

            exception.ShouldBeNull();
        });
    }

    [Fact]
    public async Task Should_Create_Child_OrganizationUnit_With_Hierarchical_Code()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var parent = await _organizationUnitAppService.CreateAsync(new CreateOrganizationUnitDto
            {
                DisplayName = "Parent",
                ParentId = null
            });

            var child = await _organizationUnitAppService.CreateAsync(new CreateOrganizationUnitDto
            {
                DisplayName = "Child",
                ParentId = parent.Id
            });

            child.ParentId.ShouldBe(parent.Id);
            child.Code.ShouldStartWith(parent.Code + ".");
        });
    }

    #endregion

    #region Get / GetList / GetChildren

    [Fact]
    public async Task Should_Get_OrganizationUnit_By_Id()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var created = await _organizationUnitAppService.CreateAsync(new CreateOrganizationUnitDto
            {
                DisplayName = "Gettable",
                ParentId = null
            });

            var fetched = await _organizationUnitAppService.GetAsync(created.Id);

            fetched.Id.ShouldBe(created.Id);
            fetched.DisplayName.ShouldBe("Gettable");
            fetched.MemberCount.ShouldBe(0);
            fetched.ChildCount.ShouldBe(0);
        });
    }

    [Fact]
    public async Task Should_Throw_EntityNotFoundException_When_OrganizationUnit_Does_Not_Exist()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Record.ExceptionAsync(async () =>
            {
                await _organizationUnitAppService.GetAsync(Guid.NewGuid());
            });

            exception.ShouldNotBeNull();
            exception.ShouldBeAssignableTo<EntityNotFoundException>();
        });
    }

    [Fact]
    public async Task Should_Get_Children_Of_OrganizationUnit()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var parent = await _organizationUnitAppService.CreateAsync(new CreateOrganizationUnitDto { DisplayName = "Parent2", ParentId = null });
            var child = await _organizationUnitAppService.CreateAsync(new CreateOrganizationUnitDto { DisplayName = "Child2", ParentId = parent.Id });

            var children = await _organizationUnitAppService.GetChildrenAsync(parent.Id);

            children.Items.ShouldContain(c => c.Id == child.Id);
        });
    }

    [Fact]
    public async Task Should_Get_Root_List()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var root = await _organizationUnitAppService.CreateAsync(new CreateOrganizationUnitDto { DisplayName = "Root3", ParentId = null });
            var child = await _organizationUnitAppService.CreateAsync(new CreateOrganizationUnitDto { DisplayName = "Child3", ParentId = root.Id });

            var roots = await _organizationUnitAppService.GetRootListAsync();

            roots.Items.ShouldContain(r => r.Id == root.Id);
            roots.Items.ShouldNotContain(r => r.Id == child.Id);
        });
    }

    #endregion

    #region Update / Delete / Move

    [Fact]
    public async Task Should_Update_OrganizationUnit_DisplayName()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var created = await _organizationUnitAppService.CreateAsync(new CreateOrganizationUnitDto { DisplayName = "Original", ParentId = null });

            var updated = await _organizationUnitAppService.UpdateAsync(created.Id, new UpdateOrganizationUnitDto
            {
                DisplayName = "Renamed"
            });

            updated.DisplayName.ShouldBe("Renamed");
        });
    }

    [Fact]
    public async Task Should_Delete_OrganizationUnit_Without_Children()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var created = await _organizationUnitAppService.CreateAsync(new CreateOrganizationUnitDto { DisplayName = "Deletable", ParentId = null });

            await _organizationUnitAppService.DeleteAsync(created.Id);

            var exists = await _organizationUnitRepository.FindAsync(created.Id);
            exists.ShouldBeNull();
        });
    }

    [Fact]
    public async Task Should_Throw_When_Deleting_OrganizationUnit_With_Children()
    {
        // Not: parent oluşturma, child oluşturma ve delete işlemleri ÜÇ AYRI, aralarında commit
        // olan WithUnitOfWorkAsync'e bölündü. Aynı UOW içinde SharedDbContext'in yanı sıra ABP
        // Identity modülünün kendi dahili DbContext'i de (aynı SQLite bağlantısına yönlendirilmiş
        // ama AYRI ChangeTracker'a sahip) devreye girdiğinden, birden fazla create'i TEK bir UOW'da
        // toplamak ara sıra SQLite'a özgü concurrency/nested-transaction hatalarına yol açabiliyor.
        // Her işlemi kendi UOW'unda commit etmek (üretimde zaten her HTTP isteğinin kendi UOW'u
        // olması gibi) bu sınırlamayı ortadan kaldırıyor.
        var parent = await WithUnitOfWorkAsync(() =>
            _organizationUnitAppService.CreateAsync(new CreateOrganizationUnitDto { DisplayName = "ParentWithChild", ParentId = null }));

        await WithUnitOfWorkAsync(() =>
            _organizationUnitAppService.CreateAsync(new CreateOrganizationUnitDto { DisplayName = "ChildOfParent", ParentId = parent.Id }));

        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _organizationUnitAppService.DeleteAsync(parent.Id);
            });

            exception.Code.ShouldBe("Shared:OrganizationUnit:HasChildren");
        });
    }

    [Fact]
    public async Task Should_Move_OrganizationUnit_To_New_Parent_And_Update_Code()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var parentA = await _organizationUnitAppService.CreateAsync(new CreateOrganizationUnitDto { DisplayName = "Parent A", ParentId = null });
            var parentB = await _organizationUnitAppService.CreateAsync(new CreateOrganizationUnitDto { DisplayName = "Parent B", ParentId = null });
            var moving = await _organizationUnitAppService.CreateAsync(new CreateOrganizationUnitDto { DisplayName = "Moving", ParentId = parentA.Id });

            var moved = await _organizationUnitAppService.MoveAsync(moving.Id, new MoveOrganizationUnitDto { NewParentId = parentB.Id });

            moved.ParentId.ShouldBe(parentB.Id);
            moved.Code.ShouldStartWith(parentB.Code + ".");
        });
    }

    [Fact]
    public async Task Should_Throw_When_Moving_OrganizationUnit_To_Its_Own_Descendant()
    {
        // Not: create'ler ayrı, commit edilen UOW'lara bölündü - bkz.
        // Should_Throw_When_Deleting_OrganizationUnit_With_Children'daki açıklama.
        var parent = await WithUnitOfWorkAsync(() =>
            _organizationUnitAppService.CreateAsync(new CreateOrganizationUnitDto { DisplayName = "Ancestor", ParentId = null }));

        var child = await WithUnitOfWorkAsync(() =>
            _organizationUnitAppService.CreateAsync(new CreateOrganizationUnitDto { DisplayName = "Descendant", ParentId = parent.Id }));

        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _organizationUnitAppService.MoveAsync(parent.Id, new MoveOrganizationUnitDto { NewParentId = child.Id });
            });

            exception.Code.ShouldBe("Shared:OrganizationUnit:CannotMoveToDescendant");
        });
    }

    #endregion

    #region User management

    [Fact]
    public async Task Should_Add_And_Remove_User_From_OrganizationUnit()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ou = await _organizationUnitAppService.CreateAsync(new CreateOrganizationUnitDto { DisplayName = "UserOu", ParentId = null });
            var user = await CreateTestUserAsync("adduser1");

            await _organizationUnitAppService.AddUserAsync(ou.Id, new AddUserToOrganizationUnitDto { UserId = user.Id });

            var usersInOu = await _organizationUnitAppService.GetUsersAsync(new GetOrganizationUnitUsersInput { OrganizationUnitId = ou.Id });
            usersInOu.Items.ShouldContain(u => u.Id == user.Id);

            await _organizationUnitAppService.RemoveUserAsync(ou.Id, user.Id);

            var usersAfterRemoval = await _organizationUnitAppService.GetUsersAsync(new GetOrganizationUnitUsersInput { OrganizationUnitId = ou.Id });
            usersAfterRemoval.Items.ShouldNotContain(u => u.Id == user.Id);
        });
    }

    [Fact]
    public async Task Should_Get_Available_Users_Excluding_Existing_Members()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ou = await _organizationUnitAppService.CreateAsync(new CreateOrganizationUnitDto { DisplayName = "AvailUsersOu", ParentId = null });
            var member = await CreateTestUserAsync("memberuser1");
            var outsider = await CreateTestUserAsync("outsideruser1");

            await _organizationUnitAppService.AddUserAsync(ou.Id, new AddUserToOrganizationUnitDto { UserId = member.Id });

            var available = await _organizationUnitAppService.GetAvailableUsersAsync(new GetOrganizationUnitUsersInput { OrganizationUnitId = ou.Id });

            available.Items.ShouldContain(u => u.Id == outsider.Id);
            available.Items.ShouldNotContain(u => u.Id == member.Id);
        });
    }

    #endregion

    #region Helpers

    private async Task<IdentityUser> CreateTestUserAsync(string userName)
    {
        var user = new IdentityUser(Guid.NewGuid(), userName, $"{userName}@test.local");
        return await _userRepository.InsertAsync(user, autoSave: true);
    }

    #endregion
}
