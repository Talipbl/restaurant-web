using Restaurant.Sync.Dtos;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Sync.Runtime
{
    /// <summary>
    /// bkz. REST-326 - buluttan gelen yapılandırmayı kutunun yereline AYNALAR.
    ///
    /// <para>
    /// Uygulama, çağıranın açtığı iş biriminin İÇİNDE koşar: yazmalar ile watermark aynı
    /// transaction'da commit edilmek zorundadır (kısmi uygulama kabul edilmez).
    /// </para>
    /// </summary>
    public interface IConfigurationSnapshotApplier
    {
        /// <returns>Uygulanan (yazılan + silinen) satır sayısı; log ve ölçüm için.</returns>
        Task<int> ApplyAsync(ConfigurationSnapshotDto snapshot, CancellationToken cancellationToken = default);
    }
}
