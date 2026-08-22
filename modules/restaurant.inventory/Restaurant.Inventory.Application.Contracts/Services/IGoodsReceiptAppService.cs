using System;
using System.Threading.Tasks;
using Restaurant.Inventory.Dtos.GoodsReceiptDtos;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Inventory.Services
{
    /// <summary>
    /// Mal kabul işlemlerini yönetir.
    /// </summary>
    public interface IGoodsReceiptAppService : IApplicationService
    {
        Task<GoodsReceiptDto> GetAsync(Guid id);

        Task<PagedResultDto<GoodsReceiptDto>> GetListAsync(GetGoodsReceiptListDto input);

        /// <summary>
        /// Tek adımda: belgeyi oluşturur, ilgili
        /// PurchaseOrderLine'ların ReceivedQuantity'sini günceller, InventoryManager.AddStockAsync
        /// üzerinden stok/maliyeti günceller ve sipariş tüm satırlarda tamamlandıysa otomatik
        /// kapatır.
        /// </summary>
        Task<GoodsReceiptDto> CreateAsync(CreateGoodsReceiptDto input);
    }
}
