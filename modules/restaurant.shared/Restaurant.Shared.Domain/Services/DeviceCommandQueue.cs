using Restaurant.Shared.Data;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using Restaurant.Shared.Repositories;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Services;
using Volo.Abp.Timing;

namespace Restaurant.Shared.Services
{
    /// <summary>
    /// bkz. REST-281 - kutu içi cihaz komut kuyruğunun domain servisi. Kuyruk kutuda yaşar ve
    /// buluttan bağımsız çalışır: internet kesikken de yazdırma ve çekmece işler.
    ///
    /// Zaman <see cref="IClock"/>'tan alınır, <c>DateTime.Now</c>'dan değil — zaman damgasını kutu
    /// vurur ve kuyruğun backoff/lease hesapları buna dayanır (bkz. ADR.md → Veri ve saat).
    /// </summary>
    public class DeviceCommandQueue : DomainService, ITransientDependency
    {
        /// <summary>
        /// Kira süresi. Kısa tutmak "iki çalışan aynı işi alır" riskini, uzun tutmak "çalışan
        /// ölünce iş takılı kalır" riskini büyütür; 2 dakika bir fiş baskısı için fazlasıyla
        /// yeterli, takılı kalma süresi olarak da katlanılabilir.
        /// </summary>
        public static readonly TimeSpan DefaultLeaseDuration = TimeSpan.FromMinutes(2);

        public static readonly TimeSpan DefaultBaseBackoff = TimeSpan.FromSeconds(5);

        public const int DefaultMaxAttempts = 5;

        private readonly IDeviceCommandRepository _deviceCommandRepository;
        private readonly ICurrentOrganizationUnit _currentOrganizationUnit;

        public DeviceCommandQueue(
            IDeviceCommandRepository deviceCommandRepository,
            ICurrentOrganizationUnit currentOrganizationUnit)
        {
            _deviceCommandRepository = deviceCommandRepository;
            _currentOrganizationUnit = currentOrganizationUnit;
        }

        /// <summary>
        /// İşi sıraya alır. Aynı <paramref name="idempotencyKey"/> ile ikinci çağrı YENİ iş üretmez,
        /// var olanı döndürür — at-least-once teslimin "deduplication" yarısı budur. Çağıranın
        /// tekrar denemesi (ör. ağ hatası sonrası) fazladan fiş veya fazladan tahsilat üretmez.
        /// </summary>
        public async Task<DeviceCommand> EnqueueAsync(
            Guid deviceId,
            DeviceCommandType commandType,
            string idempotencyKey,
            string payload)
        {
            var existing = await _deviceCommandRepository.FindByIdempotencyKeyAsync(idempotencyKey);
            if (existing != null)
            {
                return existing;
            }

            var command = new DeviceCommand(
                GuidGenerator.Create(),
                GetOrganizationUnitId(),
                deviceId,
                commandType,
                idempotencyKey,
                payload,
                Clock.Now
            );

            return await _deviceCommandRepository.InsertAsync(command, autoSave: true);
        }

        /// <summary>
        /// Sıradaki işi kiralar. Kirası düşmüş işler de alınabilir; bu, işlem ortasında ölen bir
        /// çalışanın işi sonsuza dek kilitlememesini sağlar. Alınacak iş yoksa null döner.
        /// </summary>
        public async Task<DeviceCommand?> ClaimNextAsync(string leaseOwner, TimeSpan? leaseDuration = null)
        {
            var now = Clock.Now;

            var candidates = await _deviceCommandRepository.GetClaimableAsync(
                GetOrganizationUnitId(), now, maxResultCount: 1);

            if (candidates.Count == 0)
            {
                return null;
            }

            var command = candidates[0];
            command.Claim(leaseOwner, now, leaseDuration ?? DefaultLeaseDuration);

            return await _deviceCommandRepository.UpdateAsync(command, autoSave: true);
        }

        public async Task<DeviceCommand> CompleteAsync(Guid commandId, string leaseOwner)
        {
            var command = await GetLeasedAsync(commandId, leaseOwner);

            command.Complete(Clock.Now);

            return await _deviceCommandRepository.UpdateAsync(command, autoSave: true);
        }

        /// <summary>Kesin başarısızlık - tekrar denenir, hak tükenince dead-letter'a düşer.</summary>
        public async Task<DeviceCommand> FailAsync(
            Guid commandId,
            string leaseOwner,
            string error,
            int? maxAttempts = null,
            TimeSpan? baseBackoff = null)
        {
            var command = await GetLeasedAsync(commandId, leaseOwner);

            command.Fail(
                error,
                Clock.Now,
                maxAttempts ?? DefaultMaxAttempts,
                baseBackoff ?? DefaultBaseBackoff);

            return await _deviceCommandRepository.UpdateAsync(command, autoSave: true);
        }

        /// <summary>
        /// Belirsiz sonuç - OTOMATİK TEKRAR EDİLMEZ. Ödemede tekrar denemek ikinci bir tahsilat
        /// demektir; iş mutabakat kuyruğunda görünür ve sonucu öğrenildiğinde
        /// <see cref="ResolveUnknownAsync"/> ile kapatılır.
        /// </summary>
        public async Task<DeviceCommand> MarkUnknownAsync(Guid commandId, string leaseOwner, string? detail = null)
        {
            var command = await GetLeasedAsync(commandId, leaseOwner);

            command.MarkUnknown(detail, Clock.Now);

            return await _deviceCommandRepository.UpdateAsync(command, autoSave: true);
        }

        /// <summary>Belirsiz işi, gerçek sonucu öğrenildikten sonra sonuçlandırır (sağlayıcı sorgusu veya manuel mutabakat).</summary>
        public async Task<DeviceCommand> ResolveUnknownAsync(Guid commandId, bool succeeded, string? detail = null)
        {
            var command = await _deviceCommandRepository.GetAsync(commandId);

            command.ResolveUnknown(succeeded, detail, Clock.Now);

            return await _deviceCommandRepository.UpdateAsync(command, autoSave: true);
        }

        /// <summary>Operatör görünümü: dead-letter'a düşmüş ve belirsiz kalmış işler.</summary>
        public Task<List<DeviceCommand>> GetNeedingAttentionAsync()
        {
            return _deviceCommandRepository.GetNeedingAttentionAsync(GetOrganizationUnitId());
        }

        /// <summary>Heartbeat'in buluta bildirdiği kuyruk derinliği (bkz. REST-281 bulut tarafı).</summary>
        public Task<int> GetQueueDepthAsync()
        {
            return _deviceCommandRepository.CountPendingAsync(GetOrganizationUnitId(), Clock.Now);
        }

        /// <summary>
        /// Kirayı elinde tutmayan bir çalışanın işi sonuçlandırması engellenir. Kira düşüp iş başka
        /// bir çalışana geçtiyse, eski sahibin geç gelen cevabı kabul edilmemelidir - aksi hâlde
        /// aynı iş iki kez sonuçlandırılır.
        /// </summary>
        private async Task<DeviceCommand> GetLeasedAsync(Guid commandId, string leaseOwner)
        {
            var command = await _deviceCommandRepository.GetAsync(commandId);

            if (command.LeaseOwner != leaseOwner)
            {
                throw new BusinessException(SharedErrorCodes.DeviceCommandLeaseLost)
                    .WithData("CommandId", commandId)
                    .WithData("LeaseOwner", command.LeaseOwner ?? string.Empty);
            }

            return command;
        }

        private Guid GetOrganizationUnitId()
        {
            return OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOrganizationUnit);
        }
    }
}
