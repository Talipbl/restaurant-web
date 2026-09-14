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

        /// <summary>
        /// Uygulama sonrasında kalıcı depodaki gerçek yapılandırmayı yeniden okur. Hash doğrulaması
        /// gelen DTO üzerinde yapılırsa applier'ın atladığı veya yanlış yazdığı bir alan tespit
        /// edilemez; bu görünüm doğrulamanın bağımsız tarafıdır.
        /// </summary>
        Task<ConfigurationSnapshotDto> ReadPersistedAsync(CancellationToken cancellationToken = default);
    }
}
