using Restaurant.Sync.Dtos;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Sync.Runtime
{
    /// <summary>
    /// Kimlik snapshot'ını kutunun veritabanına uygulayan sözleşme. Commit ETMEZ;
    /// atomiklik çağıranın açtığı iş biriminde sağlanır (katalogla aynı kural).
    /// </summary>
    public interface IIdentitySnapshotApplier
    {
        /// <summary>Uygulanan kayıt sayısını döner.</summary>
        Task<int> ApplyAsync(IdentitySnapshotDto snapshot, CancellationToken cancellationToken = default);
    }
}
