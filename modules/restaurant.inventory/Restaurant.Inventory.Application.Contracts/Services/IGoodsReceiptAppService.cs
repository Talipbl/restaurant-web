using System;
using System.Threading.Tasks;
using Restaurant.Inventory.Dtos.GoodsReceiptDtos;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Inventory.Services
{
    /// <summary>
    /// Mal kabul (bkz. REST-144/157/158). CreateAsync tek adımda: belgeyi oluşturur, ilgili
    /// PurchaseOrderLine'ların ReceivedQuantity'sini günceller, InventoryManager.AddStockAsync
    /// üzerinden stok/maliyeti günceller ve sipariş tüm satırlarda tamamlandıysa otomatik
    /// kapatır. Belge oluşturulduktan sonra güncellenemez/silinemez (StockTransaction gibi
    /// immutable bir kayıt) - düzeltme gerekiyorsa yeni bir stok hareketiyle telafi edilir.
    /// </summary>
    public interface IGoodsReceiptAppService : IApplicationService
    {
        Task<GoodsReceiptDto> GetAsync(Guid id);

        Task<PagedResultDto<GoodsReceiptDto>> GetListAsync(GetGoodsReceiptListDto input);

        Task<GoodsReceiptDto> CreateAsync(CreateGoodsReceiptDto input);
    }
}
