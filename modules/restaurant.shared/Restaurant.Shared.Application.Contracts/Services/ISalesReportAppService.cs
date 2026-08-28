using Restaurant.Shared.Dtos;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Restaurant.Shared.Organizations
{
    /// <summary>
    /// ISalesReportAppService arayüzü, satış raporlarıyla ilgili işlemleri tanımlar. Bu arayüz, satış raporlarını almak, dışa aktarmak ve saatlik satış yoğunluğu raporlarını oluşturmak için gerekli yöntemleri içerir.
    /// </summary>
    public interface ISalesReportAppService : IApplicationService
    {
        Task<SalesReportDto> GetAsync(GetSalesReportInput input);

        /// <summary>
        /// Belirli bir satış raporu girdisine göre combo bileşenlerinin kırılımını alır. Bu yöntem, satış raporlarıyla ilgili detaylı analizler yapmak için kullanılabilir.
        /// </summary>
        Task<List<ComboComponentBreakdownDto>> GetComboComponentBreakdownAsync(GetSalesReportInput input);

        Task<byte[]> ExportAsync(GetSalesReportInput input);

        /// <summary>
        /// Belirli bir saatlik satış yoğunluğu raporu girdisine göre rapor alır. Bu yöntem, satış yoğunluğunu analiz etmek için kullanılabilir.
        /// </summary>
        Task<HourlyDensityReportDto> GetHourlyDensityReportAsync(GetHourlyDensityReportInput input);

        Task<byte[]> ExportHourlyDensityReportAsync(GetHourlyDensityReportInput input);
    }
}
