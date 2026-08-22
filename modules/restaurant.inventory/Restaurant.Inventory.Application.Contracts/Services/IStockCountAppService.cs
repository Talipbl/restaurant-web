using System;
using System.Threading.Tasks;
using Restaurant.Inventory.Dtos.StockCountDtos;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Inventory.Services
{
    /// <summary>
    /// Envanter sayımı (bkz. REST-146/208). CreateAsync yalnızca Taslak üretir (kapsamı seçer);
    /// StartAsync ayrı bir eylemdir - teorik stok/maliyeti TAZE okuyup satırları dondurur ve tam
    /// sayımda (IsFullCount) şubeyi REST-207 üzerinden dondurur.
    /// </summary>
    public interface IStockCountAppService : IApplicationService
    {
        Task<StockCountDto> GetAsync(Guid id);

        Task<PagedResultDto<StockCountDto>> GetListAsync(GetStockCountListDto input);

        Task<StockCountDto> CreateAsync(CreateStockCountDto input);

        /// <summary>
        /// bkz. REST-208 - Taslak'ı Sayımda'ya geçirir: açık adisyon kontrolü, teorik stok/maliyet
        /// snapshot'ı ve (yalnızca IsFullCount=true ise) şube dondurma bu adımda gerçekleşir.
        /// </summary>
        Task<StockCountDto> StartAsync(Guid id);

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
