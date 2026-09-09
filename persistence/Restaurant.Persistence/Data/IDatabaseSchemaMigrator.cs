using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Persistence.Data;

/// <summary>
/// Ortak fiziksel şemanın migration sınırı. Web ve BranchBox aynı implementasyonu kullanır;
/// host'a özel ikinci bir migration yolu oluşturulmaz.
/// </summary>
public interface IDatabaseSchemaMigrator
{
    Task MigrateAsync(string? expectedSchemaVersion = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Boş bir veritabanını ilk açılış için kurar; mevcut veritabanında bekleyen migration varsa
    /// güvenli updater akışının dışına çıkmamak için başlangıcı durdurur.
    /// </summary>
    Task EnsureReadyForStartupAsync(CancellationToken cancellationToken = default);

    Task<string?> GetCurrentSchemaVersionAsync(CancellationToken cancellationToken = default);
}
