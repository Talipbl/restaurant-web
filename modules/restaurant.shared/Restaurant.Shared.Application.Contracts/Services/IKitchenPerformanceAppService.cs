using Restaurant.Shared.Dtos;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Restaurant.Shared.Organizations
{
    /// <summary>
    /// IKitchenPerformanceAppService arayüzü, mutfak performans raporlarını almak ve dışa aktarmak için kullanılan bir uygulama servisidir. Bu arayüz, mutfak performans raporlarını almak ve belirli bir giriş parametresine göre dışa aktarmak için gerekli yöntemleri tanımlar.
    /// </summary>
    public interface IKitchenPerformanceAppService : IApplicationService
    {
        Task<KitchenPerformanceReportDto> GetAsync(GetKitchenPerformanceReportInput input);

        Task<byte[]> ExportAsync(GetKitchenPerformanceReportInput input);
    }
}
