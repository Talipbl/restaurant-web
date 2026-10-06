using Restaurant.Order.Dtos;
using Restaurant.Order.Services;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Shared.Tests.Fakes
{
    /// <summary>
    /// SharedTestsModule, gerçek Order modülünü (+ kendi DbContext'ini) test host'a eklemek yerine bu
    /// hafif test double'ı kullanır (Inventory.Tests.Fakes.FakeOrderAppService ile aynı desen).
    /// Raporlama uçları FakeOrderReportAppService'tedir; burada yalnız IOrderAppService'in FİİLEN
    /// çağrılan üyeleri anlamlıdır.
    /// Sınıf IOpenOrderCountProvider'ı da (BusinessDayAppService'in bağımlılığı; imza birebir aynı)
    /// TEK implementasyonla karşılar, böylece testler AYNI SetOpenOrderCount setter'ını kullanır.
    /// </summary>
    public class FakeOrderAppService : IOrderAppService, IOpenOrderCountProvider
    {
        private readonly Dictionary<Guid, int> _openOrderCountsByOu = new();
        private readonly Dictionary<Guid, CashSessionPaymentSummaryDto> _paymentSummariesBySession = new();

        public void SetOpenOrderCount(Guid organizationUnitId, int count)
        {
            _openOrderCountsByOu[organizationUnitId] = count;
        }

        public void SetCashSessionPaymentSummary(Guid cashSessionId, CashSessionPaymentSummaryDto summary)
        {
            _paymentSummariesBySession[cashSessionId] = summary;
        }

        public Task<int> GetOpenOrderCountAsync(Guid organizationUnitId)
        {
            return Task.FromResult(_openOrderCountsByOu.TryGetValue(organizationUnitId, out var count) ? count : 0);
        }

        public Task<CashSessionPaymentSummaryDto> GetCashSessionPaymentSummaryAsync(Guid cashSessionId)
        {
            return Task.FromResult(_paymentSummariesBySession.TryGetValue(cashSessionId, out var summary)
                ? summary
                : new CashSessionPaymentSummaryDto());
        }

        public Task<Dictionary<Guid, CashSessionPaymentSummaryDto>> GetCashSessionPaymentSummariesAsync(List<Guid> cashSessionIds)
        {
            var result = _paymentSummariesBySession
                .Where(kv => cashSessionIds.Contains(kv.Key))
                .ToDictionary(kv => kv.Key, kv => kv.Value);

            return Task.FromResult(result);
        }

        public Task<OrderDto> GetAsync(Guid id) => throw new NotImplementedException();

        public Task<PagedResultDto<OrderDto>> GetListAsync(GetOrderListDto input) => throw new NotImplementedException();

        public Task<OrderDto> CreateAsync(CreateOrderDto input) => throw new NotImplementedException();

        public Task<OrderDto> UpdateServiceContextAsync(Guid id, UpdateOrderServiceContextDto input) => throw new NotImplementedException();

        public Task<OrderDto> AddLineAsync(Guid id, AddOrderLineDto input) => throw new NotImplementedException();

        public Task<OrderDto> RemoveLineAsync(Guid id, int lineId) => throw new NotImplementedException();

        public Task<OrderDto> CloseAsync(Guid id) => throw new NotImplementedException();

        public Task<OrderDto> CancelAsync(Guid id, CancelOrderDto input) => throw new NotImplementedException();

        public Task<OrderDto> FireLinesAsync(Guid id, OrderLineIdsDto input) => throw new NotImplementedException();

        public Task<OrderDto> StartPreparingLinesAsync(Guid id, OrderLineIdsDto input) => throw new NotImplementedException();

        public Task<OrderDto> MarkLinesReadyAsync(Guid id, OrderLineIdsDto input) => throw new NotImplementedException();

        public Task<OrderDto> MarkLinesDeliveredAsync(Guid id, OrderLineIdsDto input) => throw new NotImplementedException();

        public Task<OrderDto> DeliverLinesDirectlyAsync(Guid id, OrderLineIdsDto input) => throw new NotImplementedException();

        public Task<OrderDto> VoidLineAsync(Guid id, int lineId) => throw new NotImplementedException();

        public Task<OrderDto> CompLineAsync(Guid id, int lineId) => throw new NotImplementedException();

        public Task<OrderDto> WasteLineAsync(Guid id, int lineId, WasteOrderLineDto input) => throw new NotImplementedException();

        public Task<OrderDto> AddPaymentAsync(Guid id, AddPaymentDto input) => throw new NotImplementedException();

        public Task<OrderDto> ApplyDiscountAsync(Guid id, ApplyDiscountDto input) => throw new NotImplementedException();

        public Task<OrderDto> TransferOwnershipAsync(Guid id, TransferOrderOwnershipDto input) => throw new NotImplementedException();
    }
}
