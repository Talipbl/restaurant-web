using Restaurant.Sync.Localization;
using Volo.Abp.Application.Services;

namespace Restaurant.Sync;

/// <summary>
/// Modülün AppService tabanı: lokalizasyon kaynağını Sync modülüne sabitler.
/// </summary>
public abstract class AppService : ApplicationService
{
    protected AppService()
    {
        LocalizationResource = typeof(SyncResource);
        ObjectMapperContext = typeof(SyncApplicationModule);
    }
}
