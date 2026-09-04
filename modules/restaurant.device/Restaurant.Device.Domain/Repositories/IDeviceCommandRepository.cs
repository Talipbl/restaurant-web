using Restaurant.Devices.Entities;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Devices.Repositories
{
    /// <summary>bkz. REST-281 - kutu içi cihaz komut kuyruğu.</summary>
    public interface IDeviceCommandRepository : IRepository<DeviceCommand, Guid>
    {
        /// <summary>Tekilleştirme: aynı anahtarla ikinci kez sıraya alma var olan işi bulur.</summary>
        Task<DeviceCommand?> FindByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken = default);

        /// <summary>
        /// Şubede alınmayı bekleyen sıradaki işler: zamanı gelmiş bekleyen/başarısız işler ve
        /// kirası düşmüş, sahipsiz kalmış işler. En eski önce.
        /// </summary>
        Task<List<DeviceCommand>> GetClaimableAsync(
            Guid organizationUnitId,
            DateTime now,
            int maxResultCount = 1,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// bkz. REST-310 - önceki bir kutu sürecinden kalmış, hâlâ kiralı görünen işler. Kutuda tek
        /// worker koştuğu için "benim önekim ama benim sürecim değil" olan her iş sahipsizdir;
        /// kirasının kendiliğinden düşmesini beklemek yeniden başlatmayı gereksizce yavaşlatır.
        /// </summary>
        Task<List<DeviceCommand>> GetClaimedByOtherOwnersAsync(
            Guid organizationUnitId,
            string leaseOwnerPrefix,
            string currentLeaseOwner,
            CancellationToken cancellationToken = default);

        /// <summary>Operatör görünümü: müdahale bekleyen işler (dead-letter ve belirsiz sonuçlar).</summary>
        Task<List<DeviceCommand>> GetNeedingAttentionAsync(
            Guid organizationUnitId,
            CancellationToken cancellationToken = default);

        /// <summary>Heartbeat'in buluta bildirdiği kuyruk derinliği.</summary>
        Task<int> CountPendingAsync(Guid organizationUnitId, DateTime now, CancellationToken cancellationToken = default);
    }
}
