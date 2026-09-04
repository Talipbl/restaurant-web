using Restaurant.Shared.Entities;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Shared.Repositories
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

        /// <summary>Operatör görünümü: müdahale bekleyen işler (dead-letter ve belirsiz sonuçlar).</summary>
        Task<List<DeviceCommand>> GetNeedingAttentionAsync(
            Guid organizationUnitId,
            CancellationToken cancellationToken = default);

        /// <summary>Heartbeat'in buluta bildirdiği kuyruk derinliği.</summary>
        Task<int> CountPendingAsync(Guid organizationUnitId, DateTime now, CancellationToken cancellationToken = default);
    }
}
