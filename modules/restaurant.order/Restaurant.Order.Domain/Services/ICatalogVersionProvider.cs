using System;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Order.Services
{
    /// <summary>
    /// bkz. REST-296 - siparişe vurulacak katalog sürümünü veren dikiş.
    ///
    /// Order modülü senkronu TANIMAZ ve tanımamalıdır (bağımlılık yönü: Sync → Order). Sipariş
    /// yalnızca "elimdeki katalog hangi sürüm" diye sorar; cevabı kim üretiyorsa host onu
    /// kaydeder. Bulutta cevap <c>null</c>'dır - bulut kataloğun kaynağıdır, kopyası değil.
    /// </summary>
    public interface ICatalogVersionProvider
    {
        Task<DateTime?> GetCurrentVersionAsync();
    }

    /// <summary>
    /// Varsayılan sağlayıcı: sürüm yok. Bulut host'unda geçerli olan budur; şube kutusu bunu
    /// kendi gerçek sağlayıcısıyla değiştirir (bkz. Restaurant.Sync.BranchBox).
    /// </summary>
    public class NullCatalogVersionProvider : ICatalogVersionProvider, ISingletonDependency
    {
        public Task<DateTime?> GetCurrentVersionAsync() => Task.FromResult<DateTime?>(null);
    }
}
