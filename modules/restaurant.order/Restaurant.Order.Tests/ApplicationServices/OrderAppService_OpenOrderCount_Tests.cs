using System;
using System.Threading.Tasks;
using Restaurant.Order.Dtos;
using Restaurant.Order.Services;
using Restaurant.Shared.Data;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Xunit;

namespace Restaurant.Order.Tests.ApplicationServices;

/// <summary>
/// bkz. REST-208 - GetOpenOrderCountAsync, Inventory'nin StockCountAppService.StartAsync'i
/// tarafından tam sayım başlatılmadan önce "açık adisyon var mı" kontrolünde kullanılır. Ambient
/// IMultiOrganizationUnit filtresini bilinçli olarak devre dışı bırakıp AÇIKÇA verilen şubeye göre
/// sayar (bkz. GetDiscountMarginReportAsync'teki aynı desen).
/// </summary>
public class OrderAppService_OpenOrderCount_Tests : OrderIntegrationTestBase
{
    private readonly IOrderAppService _orderAppService;
    private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
    private readonly ICurrentOrganizationUnit _currentOu;

    public OrderAppService_OpenOrderCount_Tests()
    {
        _orderAppService = GetRequiredService<IOrderAppService>();
        _organizationUnitRepository = GetRequiredService<IRepository<OrganizationUnit, Guid>>();
        _currentOu = GetRequiredService<ICurrentOrganizationUnit>();
    }

    private async Task<OrganizationUnit> CreateBranchAsync(string code)
    {
        var branch = new OrganizationUnit(Guid.NewGuid(), "Test Branch " + code);
        typeof(OrganizationUnit).GetProperty(nameof(OrganizationUnit.Code))!.SetValue(branch, code);
        return await _organizationUnitRepository.InsertAsync(branch, autoSave: true);
    }

    [Fact]
    public async Task Should_Count_Only_Open_Orders_In_Given_Branch()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchA = await CreateBranchAsync("OOC-A");
            var branchB = await CreateBranchAsync("OOC-B");

            _currentOu.Change(branchA.Id);
            var orderA1 = await _orderAppService.CreateAsync(new CreateOrderDto
            {
                ServiceType = (int)ServiceType.Takeaway,
                SalesChannel = (int)SalesChannel.InStore
            });
            await _orderAppService.CreateAsync(new CreateOrderDto
            {
                ServiceType = (int)ServiceType.Takeaway,
                SalesChannel = (int)SalesChannel.InStore
            });

            _currentOu.Change(branchB.Id);
            await _orderAppService.CreateAsync(new CreateOrderDto
            {
                ServiceType = (int)ServiceType.Takeaway,
                SalesChannel = (int)SalesChannel.InStore
            });

            (await _orderAppService.GetOpenOrderCountAsync(branchA.Id)).ShouldBe(2);
            (await _orderAppService.GetOpenOrderCountAsync(branchB.Id)).ShouldBe(1);

            // Bir siparişi iptal edince açık sayısı düşmeli - kapalı/iptal siparişler sayılmaz
            await _orderAppService.CancelAsync(orderA1.Id, new CancelOrderDto());

            (await _orderAppService.GetOpenOrderCountAsync(branchA.Id)).ShouldBe(1);
        });
    }

    [Fact]
    public async Task Should_Return_Zero_For_Branch_Without_Any_Orders()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync("OOC-EMPTY");

            (await _orderAppService.GetOpenOrderCountAsync(branch.Id)).ShouldBe(0);
        });
    }
}
