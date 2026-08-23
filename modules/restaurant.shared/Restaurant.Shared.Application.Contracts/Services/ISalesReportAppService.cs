using Restaurant.Shared.Dtos;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Restaurant.Shared.Organizations
{
    /// <summary>bkz. REST-222 - günlük satış raporu; REST-187 (menü mühendisliği) İLE AYNI VERİDEN beslenir ama analitik değil, düz bir dökümdür.</summary>
    public interface ISalesReportAppService : IApplicationService
    {
        Task<SalesReportDto> GetAsync(GetSalesReportInput input);

        /// <summary>bkz. SalesReportDto - kombo bileşen dağılımı kabul kriteri gereği TAMAMEN ayrı bir görünüm.</summary>
        Task<List<ComboComponentBreakdownDto>> GetComboComponentBreakdownAsync(GetSalesReportInput input);

        Task<byte[]> ExportAsync(GetSalesReportInput input);
    }
}
