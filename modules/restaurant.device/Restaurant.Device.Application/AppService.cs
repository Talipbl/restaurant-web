using Restaurant.Devices.Localization;
using Volo.Abp.Application.Services;

namespace Restaurant.Devices;

/// <summary>
/// Modülün AppService tabanı: lokalizasyon kaynağını ve ObjectMapper bağlamını Devices modülüne
/// sabitler. Shared'ın aynı adlı tabanının karşılığı — kopya değil, farklı bağlam.
/// </summary>
public abstract class AppService : ApplicationService
{
    protected AppService()
    {
        LocalizationResource = typeof(DevicesResource);
        ObjectMapperContext = typeof(DevicesApplicationModule);
    }
}
