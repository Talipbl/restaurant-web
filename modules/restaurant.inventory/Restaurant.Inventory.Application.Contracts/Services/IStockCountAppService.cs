using System;
using System.Threading.Tasks;
using Restaurant.Inventory.Dtos.StockCountDtos;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Inventory.Services
{
    /// <summary>
    /// Envanter sayımı (bkz. REST-146). CreateAsync tek adımda: oturumu oluşturur VE kapsamdaki
    /// malzemelerin teorik stok/maliyetini dondurarak satırları oluşturur (bkz. StockCount.Start).
    /// </summary>
    public interface IStockCountAppService : IApplicationService
    {
        Task<StockCountDto> GetAsync(Guid id);

        Task<PagedResultDto<StockCountDto>> GetListAsync(GetStockCountListDto input);

        Task<StockCountDto> CreateAsync(CreateStockCountDto input);

        Task<StockCountDto> SetLineActualQuantityAsync(Guid id, Guid ingredientId, SetStockCountLineActualQuantityDto input);

        /// <summary>
        /// Onaylar ve sayılmış (ActualQuantity dolu), farkı sıfır olmayan her satır için DELTA
        /// (fiili - dondurulmuş teorik) kadar Adjustment stok hareketi yazar - mutlak atama YAPMAZ
        /// (bkz. REST-167). Negatif fark AllowNegativeStock ayarını bypass eder.
        /// </summary>
        Task<StockCountDto> ApproveAsync(Guid id);

        Task<StockCountDto> CancelAsync(Guid id);
    }
}
