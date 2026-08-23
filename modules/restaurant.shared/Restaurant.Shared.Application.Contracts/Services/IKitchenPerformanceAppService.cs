using Restaurant.Shared.Dtos;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Restaurant.Shared.Organizations
{
    /// <summary>bkz. REST-229 - mutfak hazırlık süresi raporu (hazırlık/servis/toplam süre, departman/varyant/saat kırılımı, eşik aşımı).</summary>
    public interface IKitchenPerformanceAppService : IApplicationService
    {
        Task<KitchenPerformanceReportDto> GetAsync(GetKitchenPerformanceReportInput input);

        Task<byte[]> ExportAsync(GetKitchenPerformanceReportInput input);
    }
}
