using Restaurant.Sync.Dtos;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Sync.Runtime
{
    /// <summary>
    /// bkz. REST-296 - kutunun buluttan katalog çekme sözleşmesi.
    ///
    /// Arayüz olarak durmasının sebebi test edilebilirlik değil sadece: kutu ile bulut arasındaki
    /// TEK dış bağımlılık burasıdır ve senkron mantığının (durum yönetimi, atomik uygulama,
    /// bayatlık) hiçbiri gerçek bir HTTP çağrısına bağlı olmadan doğrulanabilmelidir.
    /// </summary>
    public interface ICatalogSyncClient
    {
        /// <summary>
        /// Buluttan snapshot ister. Ağ hatası istisna olarak yukarı çıkar; "kutu tanınmadı"
        /// ise istisna DEĞİLDİR, <c>Accepted=false</c> taşıyan bir yanıttır.
        /// </summary>
        Task<CatalogSnapshotDto> FetchAsync(DateTime? since, CancellationToken cancellationToken = default);

        Task<CatalogSnapshotDto> FetchAsync(DateTime? since, Guid? feedGeneration,
            long? afterSequence, CancellationToken cancellationToken = default)
            => FetchAsync(since, cancellationToken);
    }
}
