using System;
using System.Security.Claims;
using System.Threading.Tasks;
using Restaurant.Order.Features;
using Restaurant.Order.Services;
using Restaurant.Shared.Data;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Organizations;
using Restaurant.Shared.Tests.Fakes;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Features;
using Volo.Abp.Identity;
using Volo.Abp.Security.Claims;
using Xunit;

namespace Restaurant.Shared.Tests.ApplicationServices;

/// <summary>bkz. IBusinessDayAppService sınıf üstü açıklaması (REST-215) - iş günü açma/kapama; BusinessDayDto.OpenedByUserName/ClosedByUserName'in Identity modülünden doğru çözüldüğünü doğrular.</summary>
public class BusinessDayAppService_Tests : SharedIntegrationTestBase
{
    private readonly IBusinessDayAppService _businessDayAppService;
    private readonly ICurrentOrganizationUnit _currentOu;
    private readonly ICurrentPrincipalAccessor _principalAccessor;
    private readonly IRepository<IdentityUser, Guid> _userRepository;
    private readonly FakeOrderAppService _fakeOrderAppService;
    private readonly FakeFeatureChecker _featureChecker;

    public BusinessDayAppService_Tests()
    {
        _businessDayAppService = GetRequiredService<IBusinessDayAppService>();
        _currentOu = GetRequiredService<ICurrentOrganizationUnit>();
        _principalAccessor = GetRequiredService<ICurrentPrincipalAccessor>();
        _userRepository = GetRequiredService<IRepository<IdentityUser, Guid>>();
        _fakeOrderAppService = (FakeOrderAppService)GetRequiredService<IOrderAppService>();
        _featureChecker = (FakeFeatureChecker)GetRequiredService<IFeatureChecker>();
    }

    private IDisposable SetCurrentUser(Guid userId)
    {
        var identity = new ClaimsIdentity();
        identity.AddClaim(new Claim(AbpClaimTypes.UserId, userId.ToString()));
        return _principalAccessor.Change(new ClaimsPrincipal(identity));
    }

    private async Task<IdentityUser> CreateTestUserAsync(string userName)
    {
        var user = new IdentityUser(Guid.NewGuid(), userName, $"{userName}@test.local");
        return await _userRepository.InsertAsync(user, autoSave: true);
    }

    [Fact]
    public async Task OpenAsync_And_CloseAsync_Should_Resolve_UserNames_For_Both_Different_Users()
    {
        var ouId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            var opener = await CreateTestUserAsync("acilis-kullanici");
            var closer = await CreateTestUserAsync("kapanis-kullanici");

            BusinessDayDto opened;
            using (SetCurrentUser(opener.Id))
            {
                _currentOu.Change(ouId);
                opened = await _businessDayAppService.OpenAsync();
            }

            opened.OpenedByUserId.ShouldBe(opener.Id);
            opened.OpenedByUserName.ShouldBe("acilis-kullanici");
            opened.ClosedByUserId.ShouldBeNull();
            opened.ClosedByUserName.ShouldBeNull();

            BusinessDayDto closed;
            using (SetCurrentUser(closer.Id))
            {
                _currentOu.Change(ouId);
                closed = await _businessDayAppService.CloseAsync();
            }

            // bkz. Jira - açan ve kapatan FARKLI kişiler olabilir, ikisi de KENDİ isimleriyle görünmeli.
            closed.OpenedByUserId.ShouldBe(opener.Id);
            closed.OpenedByUserName.ShouldBe("acilis-kullanici");
            closed.ClosedByUserId.ShouldBe(closer.Id);
            closed.ClosedByUserName.ShouldBe("kapanis-kullanici");
        });
    }

    /// <summary>bkz. REST-259/REST-260 - Order feature kapalıysa "açık adisyon" kavramı yok;
    /// StockCountAppService_Tests.Should_Not_Throw_When_Order_Feature_Disabled_Even_With_Open_Orders
    /// İLE AYNI desen.</summary>
    [Fact]
    public async Task CloseAsync_Should_Not_Throw_When_Order_Feature_Disabled_Even_With_Open_Orders()
    {
        var ouId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            var opener = await CreateTestUserAsync("acilis-kullanici-feature");

            using (SetCurrentUser(opener.Id))
            {
                _currentOu.Change(ouId);
                await _businessDayAppService.OpenAsync();
            }

            _fakeOrderAppService.SetOpenOrderCount(ouId, 2);

            _featureChecker.SetEnabled(OrderFeatures.GroupName, false);
            try
            {
                using (SetCurrentUser(opener.Id))
                {
                    _currentOu.Change(ouId);
                    await Should.NotThrowAsync(() => _businessDayAppService.CloseAsync());
                }
            }
            finally
            {
                _featureChecker.SetEnabled(OrderFeatures.GroupName, true);
            }
        });
    }

    /// <summary>bkz. CashSessionAppService.CashierDisplayName sınıf üstü açıklaması İLE AYNI ilke - silinmiş/bulunamayan kullanıcı için sahte bir isim üretilmez, null bırakılır.</summary>
    [Fact]
    public async Task OpenAsync_Should_Leave_UserName_Null_When_User_Not_Found()
    {
        var ouId = Guid.NewGuid();
        var unknownUserId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            BusinessDayDto opened;
            using (SetCurrentUser(unknownUserId))
            {
                _currentOu.Change(ouId);
                opened = await _businessDayAppService.OpenAsync();
            }

            opened.OpenedByUserId.ShouldBe(unknownUserId);
            opened.OpenedByUserName.ShouldBeNull();
        });
    }

    [Fact]
    public async Task GetCurrentAsync_And_GetListAsync_Should_Also_Resolve_UserNames()
    {
        var ouId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            var opener = await CreateTestUserAsync("liste-kullanici");

            using (SetCurrentUser(opener.Id))
            {
                _currentOu.Change(ouId);
                await _businessDayAppService.OpenAsync();
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(ouId);

            var current = await _businessDayAppService.GetCurrentAsync();
            current.ShouldNotBeNull();
            current!.OpenedByUserName.ShouldBe("liste-kullanici");

            var list = await _businessDayAppService.GetListAsync(new Volo.Abp.Application.Dtos.PagedAndSortedResultRequestDto());
            list.Items.ShouldContain(d => d.OpenedByUserName == "liste-kullanici");
        });
    }
}
