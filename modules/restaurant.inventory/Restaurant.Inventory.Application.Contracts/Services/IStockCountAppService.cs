using System;
using System.Threading.Tasks;
using Restaurant.Inventory.Dtos.StockCountDtos;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Inventory.Services
{
    /// <summary>
    /// Envanter sayımı uçları.
    /// Create taslak üretir, Start ise ölçüm ve dondurma adımını yürütür.
    /// </summary>
    public interface IStockCountAppService : IApplicationService
    {
        Task<StockCountDto> GetAsync(Guid id);

        Task<PagedResultDto<StockCountDto>> GetListAsync(GetStockCountListDto input);

        Task<StockCountDto> CreateAsync(CreateStockCountDto input);

        /// <summary>
        /// Taslak'ı Sayımda'ya geçirir.
        /// Açık adisyon kontrolü ve şube dondurma bu adımda gerçekleşir.
        /// </summary>
        Task<StockCountDto> StartAsync(Guid id);

        Task<StockCountDto> SetLineActualQuantityAsync(Guid id, Guid ingredientId, SetStockCountLineActualQuantityDto input);

        /// <summary>
        /// Sayımı onaylar ve farkı sıfır olmayan satırlar için delta Adjustment hareketi yazar.
        /// Negatif fark AllowNegativeStock ayarını bypass eder.
        /// </summary>
        Task<StockCountDto> ApproveAsync(Guid id);

        Task<StockCountDto> CancelAsync(Guid id);
    }
}
