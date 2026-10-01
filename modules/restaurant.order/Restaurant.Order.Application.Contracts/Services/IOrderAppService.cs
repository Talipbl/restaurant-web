using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Restaurant.Order.Dtos;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Order.Services
{
    public interface IOrderAppService : IApplicationService
    {
        Task<OrderDto> GetAsync(Guid id);

        Task<PagedResultDto<OrderDto>> GetListAsync(GetOrderListDto input);

        /// <summary>
        /// O anki (ambient) şubede yeni, boş bir sipariş açar; sipariş numarası otomatik üretilir.
        /// </summary>
        Task<OrderDto> CreateAsync(CreateOrderDto input);

        Task<OrderDto> UpdateServiceContextAsync(Guid id, UpdateOrderServiceContextDto input);

        Task<OrderDto> AddLineAsync(Guid id, AddOrderLineDto input);

        Task<OrderDto> RemoveLineAsync(Guid id, int lineId);

        /// <summary>
        /// Siparişi kapatır - yalnızca tüm satırlar tamamlanmış (Teslim/İptal/İkram/Zayi) ve
        /// sipariş tam ödenmişse mümkündür (bkz. Order.Close). Stok düşümü mutfağa gönderme
        /// anında zaten yapıldığından, kapanışta ayrıca bir event yayınlanmaz.
        /// </summary>
        Task<OrderDto> CloseAsync(Guid id);

        /// <summary>
        /// Siparişi iptal eder. Başarılı olursa bilgilendirme amaçlı OrderCancelledEto, mutfağa
        /// gönderilmişken Zayi'ye dönüşen her satır için ayrıca bir OrderLineVoidedEto yayınlanır.
        /// </summary>
        Task<OrderDto> CancelAsync(Guid id, CancelOrderDto input);

        /// <summary>Seçili satırları Mutfakta'ya alır. Başarılı olursa OrderLineFiredEto yayınlanır.</summary>
        Task<OrderDto> FireLinesAsync(Guid id, OrderLineIdsDto input);

        /// <summary>KDS'de seçili, mutfaktaki satırları hazırlamaya alır.</summary>
        Task<OrderDto> StartPreparingLinesAsync(Guid id, OrderLineIdsDto input);

        Task<OrderDto> MarkLinesReadyAsync(Guid id, OrderLineIdsDto input);

        Task<OrderDto> MarkLinesDeliveredAsync(Guid id, OrderLineIdsDto input);

        /// <summary>
        /// Seçili satırları doğrudan Teslim edildi olarak işaretler. Başarılı olursa OrderLineDeliveredEto yayınlanır.
        /// </summary>
        Task<OrderDto> DeliverLinesDirectlyAsync(Guid id, OrderLineIdsDto input);

        /// <summary>Mutfağa hiç gönderilmemiş (Yeni) bir satırı iptal eder - stok hareketi olmadığından event yayınlanmaz.</summary>
        Task<OrderDto> VoidLineAsync(Guid id, int lineId);

        /// <summary>Fired bir satırı İkram olarak işaretler. Başarılı olursa OrderLineVoidedEto (Type=Comp) yayınlanır.</summary>
        Task<OrderDto> CompLineAsync(Guid id, int lineId);

        /// <summary>Fired bir satırı Zayi olarak işaretler. Başarılı olursa OrderLineVoidedEto (Type=Waste) yayınlanır.</summary>
        Task<OrderDto> WasteLineAsync(Guid id, int lineId, WasteOrderLineDto input);

        /// <summary>Siparişe ödeme ekler. Ödeme, kalan ödenmemiş tutarı aşamaz (bkz. Order.AddPayment).</summary>
        Task<OrderDto> AddPaymentAsync(Guid id, AddPaymentDto input);

        /// <summary>
        /// Siparişe indirim uygular. İndirim, kalan ödenmemiş tutarı aşamaz (bkz. Order.ApplyDiscount).
        /// </summary>
        Task<OrderDto> ApplyDiscountAsync(Guid id, ApplyDiscountDto input);

        /// <summary>
        /// Sipariş sahipliğini mevcut otoriteden buluta veya bir şubeye açıkça devreder.
        /// Ağdan kopuk bir şubeyi merkezden zorla ele geçirmez.
        /// </summary>
        Task<OrderDto> TransferOwnershipAsync(Guid id, TransferOrderOwnershipDto input);

        Task<int> GetOpenOrderCountAsync(Guid organizationUnitId);

        /// <summary>
        /// Kasa oturumunun ödemelerini özetler: nakit, kart, yemek kartı, diğer ve bahşiş toplamları.
        /// </summary>
        Task<CashSessionPaymentSummaryDto> GetCashSessionPaymentSummaryAsync(Guid cashSessionId);

        /// <summary>
        /// Kasa oturumlarının ödemelerini özetler: nakit, kart, yemek kartı, diğer ve bahşiş toplamları.
        /// </summary>
        Task<Dictionary<Guid, CashSessionPaymentSummaryDto>> GetCashSessionPaymentSummariesAsync(List<Guid> cashSessionIds);
    }
}
