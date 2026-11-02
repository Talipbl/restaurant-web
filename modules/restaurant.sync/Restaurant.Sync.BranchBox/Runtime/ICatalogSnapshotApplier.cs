using Restaurant.Sync.Dtos;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Sync.Runtime
{
    /// <summary>
    /// Snapshot'ı kutunun veritabanına uygulayan sözleşme. Commit ETMEZ;
    /// atomiklik çağıranın açtığı iş biriminde sağlanır.
    /// </summary>
    public interface ICatalogSnapshotApplier
    {
        /// <summary>Uygulanan kayıt sayısını döner.</summary>
        Task<int> ApplyAsync(CatalogSnapshotDto snapshot, CancellationToken cancellationToken = default);
    }
}
