using System;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.Order.Etos;
using Restaurant.Order.Services;
using Restaurant.Shared.Organizations;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EventBus.Local;
using Volo.Abp.Identity;
using Volo.Abp.Uow;
using Xunit;
using OrderEntity = Restaurant.Order.Entities.Order;

namespace Restaurant.Order.Tests.ApplicationServices;

/// <summary>
/// OrderAppService.CloseAsync/CancelAsync'in OrderCompletedEto/OrderCancelledEto'yu gerçekten
/// yayınladığını ve bu yayınlamanın sipariş işlemiyle AYNI unit of work içinde tutarlı olduğunu
/// (yalnızca UOW başarıyla commit olursa event'in dispatch edildiğini) doğrular (bkz. REST-131).
/// </summary>
public class OrderAppService_EventPublishing_Tests : OrderIntegrationTestBase
{
    private readonly IOrderAppService _orderAppService;
    private readonly OrderManager _orderManager;
    private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
    private readonly IRepository<OrderEntity, Guid> _orderRepository;
    private readonly ILocalEventBus _localEventBus;

    public OrderAppService_EventPublishing_Tests()
    {
        _orderAppService = GetRequiredService<IOrderAppService>();
        _orderManager = GetRequiredService<OrderManager>();
        _organizationUnitRepository = GetRequiredService<IRepository<OrganizationUnit, Guid>>();
        _orderRepository = GetRequiredService<IRepository<OrderEntity, Guid>>();
        _localEventBus = GetRequiredService<ILocalEventBus>();
    }

    private async Task<OrganizationUnit> CreateBranchAsync(string code = "00001")
    {
        var branch = new OrganizationUnit(Guid.NewGuid(), "Test Branch");
        typeof(OrganizationUnit).GetProperty(nameof(OrganizationUnit.Code))!.SetValue(branch, code);
        return await _organizationUnitRepository.InsertAsync(branch, autoSave: true);
    }

    /// <summary>Order.Close() yalnızca tam ödenmiş + Delivered durumundaki siparişte çalışır.</summary>
    private async Task<OrderEntity> CreateReadyToCloseOrderAsync(Guid branchId)
    {
        var order = await _orderManager.CreateOrderAsync(branchId);
        order.AddLine(Guid.NewGuid(), quantity: 1, unitPrice: 25m);
        order.AddPayment(PaymentType.Cash, 25m, DateTime.Now);
        order.StartPreparing();
        order.MarkDelivered();
        await _orderRepository.InsertAsync(order, autoSave: true);
        return order;
    }

    [Fact]
    public async Task CloseAsync_Should_Publish_OrderCompletedEto()
    {
        OrderCompletedEto? captured = null;
        using var subscription = _localEventBus.Subscribe<OrderCompletedEto>(e =>
        {
            captured = e;
            return Task.CompletedTask;
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var order = await CreateReadyToCloseOrderAsync(branch.Id);

            var dto = await _orderAppService.CloseAsync(order.Id);
            dto.Status.ShouldBe((int)OrderStatus.Closed);
        });

        captured.ShouldNotBeNull();
        captured!.Lines.Count.ShouldBe(1);
        captured.Lines[0].Quantity.ShouldBe(1m);
    }

    [Fact]
    public async Task CancelAsync_Should_Publish_OrderCancelledEto()
    {
        OrderCancelledEto? captured = null;
        using var subscription = _localEventBus.Subscribe<OrderCancelledEto>(e =>
        {
            captured = e;
            return Task.CompletedTask;
        });

        var orderId = await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var order = await _orderManager.CreateOrderAsync(branch.Id);
            await _orderRepository.InsertAsync(order, autoSave: true);

            var dto = await _orderAppService.CancelAsync(order.Id);
            dto.Status.ShouldBe((int)OrderStatus.Cancelled);

            return order.Id;
        });

        captured.ShouldNotBeNull();
        captured!.OrderId.ShouldBe(orderId);
    }

    /// <summary>
    /// Unit of work tamamlanmadan (ör. sonraki bir adımda hata olup rollback olsaydı) event'in
    /// GERÇEKTEN dispatch edilmediğini doğrular - "aynı UOW içinde tutarlılık" kriterinin asıl
    /// kanıtı budur.
    /// </summary>
    [Fact]
    public async Task Event_Should_Not_Be_Published_When_UnitOfWork_Does_Not_Complete()
    {
        OrderCompletedEto? captured = null;
        using var subscription = _localEventBus.Subscribe<OrderCompletedEto>(e =>
        {
            captured = e;
            return Task.CompletedTask;
        });

        using (var scope = ServiceProvider.CreateScope())
        {
            var uowManager = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>();

            using (uowManager.Begin(new AbpUnitOfWorkOptions()))
            {
                var branch = await CreateBranchAsync();
                var order = await CreateReadyToCloseOrderAsync(branch.Id);

                var orderAppService = scope.ServiceProvider.GetRequiredService<IOrderAppService>();
                await orderAppService.CloseAsync(order.Id);

                // uow.CompleteAsync() bilerek ÇAĞRILMADI - rollback simülasyonu.
            }
        }

        captured.ShouldBeNull();
    }
}
