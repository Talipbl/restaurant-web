using Restaurant.Inventory.Dtos.PurchaseOrderDtos;
using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Inventory.Services
{
    public interface IPurchaseOrderAppService : IApplicationService
    {
        Task<PurchaseOrderDto> GetAsync(Guid id);

        Task<PagedResultDto<PurchaseOrderDto>> GetListAsync(GetPurchaseOrderListDto input);

        /// <summary>
        /// O anki (ambient) şubede Taslak durumunda yeni bir sipariş açar; sipariş numarası
        /// otomatik üretilir (bkz. REST-152).
        /// </summary>
        Task<PurchaseOrderDto> CreateAsync(CreatePurchaseOrderDto input);

        /// <summary>Sipariş başlığını günceller - yalnızca Taslak/Onay Bekliyor durumunda mümkündür.</summary>
        Task<PurchaseOrderDto> UpdateHeaderAsync(Guid id, UpdatePurchaseOrderHeaderDto input);

        Task<PurchaseOrderDto> AddLineAsync(Guid id, AddPurchaseOrderLineDto input);

        Task<PurchaseOrderDto> UpdateLineAsync(Guid id, int lineId, UpdatePurchaseOrderLineDto input);

        Task<PurchaseOrderDto> RemoveLineAsync(Guid id, int lineId);

        /// <summary>Yalnızca Taslak durumundaki siparişler silinebilir.</summary>
        Task DeleteAsync(Guid id);

        /// <summary>Taslak -> Onay Bekliyor.</summary>
        Task<PurchaseOrderDto> SubmitForApprovalAsync(Guid id);

        /// <summary>
        /// Onay Bekliyor -> Onaylandı. Onaylama izni (Procurement.PurchaseOrders.Approve),
        /// oluşturma/düzenleme izninden ayrıdır (bkz. REST-153).
        /// </summary>
        Task<PurchaseOrderDto> ApproveAsync(Guid id);

        /// <summary>Onay Bekliyor/Onaylandı -> Taslak. Önceki onayın kim/ne zaman bilgisi korunur.</summary>
        Task<PurchaseOrderDto> RevertToDraftAsync(Guid id);

        /// <summary>Onaylandı -> Gönderildi.</summary>
        Task<PurchaseOrderDto> MarkAsSentAsync(Guid id);

        /// <summary>Elle kapatma.</summary>
        Task<PurchaseOrderDto> CloseAsync(Guid id);

        /// <summary>İptal - Kapalı/İptal dışındaki her durumdan mümkündür.</summary>
        Task<PurchaseOrderDto> CancelAsync(Guid id);
    }
}
