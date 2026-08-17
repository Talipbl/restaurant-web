using System;
using System.Linq;
using System.Threading.Tasks;
using Restaurant.Order.Dtos;
using Restaurant.Order.Entities;
using Restaurant.Order.Services;
using Restaurant.Shared.Data;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Xunit;
using OrderEntity = Restaurant.Order.Entities.Order;

namespace Restaurant.Order.Tests.ApplicationServices;

/// <summary>
/// OrderAppService.CreateAsync'in ServiceType/TableId parametrelerini (REST-105) ve
/// GetListAsync'in ServiceType filtresini doğrular.
/// </summary>
public class OrderAppService_Tests : OrderIntegrationTestBase
{
    private readonly IOrderAppService _orderAppService;
    private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
    private readonly IRepository<Table, Guid> _tableRepository;
    private readonly ICurrentOrganizationUnit _currentOu;

    public OrderAppService_Tests()
    {
        _orderAppService = GetRequiredService<IOrderAppService>();
        _organizationUnitRepository = GetRequiredService<IRepository<OrganizationUnit, Guid>>();
        _tableRepository = GetRequiredService<IRepository<Table, Guid>>();
        _currentOu = GetRequiredService<ICurrentOrganizationUnit>();
    }

    private async Task<OrganizationUnit> CreateBranchAsync(string code = "00001")
    {
        var branch = new OrganizationUnit(Guid.NewGuid(), "Test Branch");
        typeof(OrganizationUnit).GetProperty(nameof(OrganizationUnit.Code))!.SetValue(branch, code);
        return await _organizationUnitRepository.InsertAsync(branch, autoSave: true);
    }

    [Fact]
    public async Task CreateAsync_Should_Create_Takeaway_Order_Without_Table()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            _currentOu.Change(branch.Id);

            var dto = await _orderAppService.CreateAsync(new CreateOrderDto
            {
                ServiceType = (int)ServiceType.Takeaway,
                SalesChannel = (int)SalesChannel.InStore
            });

            dto.ServiceType.ShouldBe((int)ServiceType.Takeaway);
            dto.TableId.ShouldBeNull();
            dto.OrganizationUnitId.ShouldBe(branch.Id);
        });
    }

    [Fact]
    public async Task CreateAsync_Should_Create_DineIn_Order_And_Occupy_Table()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            _currentOu.Change(branch.Id);

            var table = new Table(Guid.NewGuid(), branch.Id, "T1");
            await _tableRepository.InsertAsync(table, autoSave: true);

            var dto = await _orderAppService.CreateAsync(new CreateOrderDto
            {
                ServiceType = (int)ServiceType.DineIn,
                TableId = table.Id,
                SalesChannel = (int)SalesChannel.InStore
            });

            dto.ServiceType.ShouldBe((int)ServiceType.DineIn);
            dto.TableId.ShouldBe(table.Id);

            var reloadedTable = await _tableRepository.GetAsync(table.Id);
            reloadedTable.IsOccupied.ShouldBeTrue();
        });
    }

    [Fact]
    public async Task CreateAsync_Should_Throw_When_DineIn_Without_TableId()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            _currentOu.Change(branch.Id);

            var exception = await Record.ExceptionAsync(() => _orderAppService.CreateAsync(new CreateOrderDto
            {
                ServiceType = (int)ServiceType.DineIn,
                SalesChannel = (int)SalesChannel.InStore
            }));

            exception.ShouldNotBeNull();
            exception.ShouldBeOfType<BusinessException>();
            ((BusinessException)exception).Code.ShouldBe(OrderErrorCodes.TableRequiredForDineIn);
        });
    }

    [Fact]
    public async Task GetListAsync_Should_Filter_By_ServiceType()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            _currentOu.Change(branch.Id);

            var table = new Table(Guid.NewGuid(), branch.Id, "T1");
            await _tableRepository.InsertAsync(table, autoSave: true);

            await _orderAppService.CreateAsync(new CreateOrderDto { ServiceType = (int)ServiceType.Takeaway, SalesChannel = (int)SalesChannel.InStore });
            await _orderAppService.CreateAsync(new CreateOrderDto { ServiceType = (int)ServiceType.DineIn, TableId = table.Id, SalesChannel = (int)SalesChannel.InStore });

            var result = await _orderAppService.GetListAsync(new GetOrderListDto
            {
                ServiceType = (int)ServiceType.DineIn
            });

            result.TotalCount.ShouldBe(1L);
            result.Items.Single().ServiceType.ShouldBe((int)ServiceType.DineIn);
        });
    }
}
