using Restaurant.Sync.Dtos;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Sync.Runtime
{
    /// <summary>
    /// bkz. REST-326 - buluttan yapılandırma anlık görüntüsünü çeken taşıma katmanı.
    /// Arayüz olmasının sebebi testlerde bulutu yerine koyabilmek.
    /// </summary>
    public interface IConfigurationSyncClient
    {
        /// <param name="knownHash">
        /// Kutunun UYGULADIĞI yapılandırmanın özeti; bulut aynısını hesaplarsa gövde boş gelir.
        /// </param>
        Task<ConfigurationSnapshotDto> FetchAsync(
            string? knownHash, CancellationToken cancellationToken = default);
    }
}
