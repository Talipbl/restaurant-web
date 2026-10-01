using Restaurant.Devices.Enums;
using Restaurant.Shared.Organizations;
using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Devices.Entities
{
    /// <summary>
    /// bkz. REST-281 - şube kutusunun cihazlarına gönderdiği bir iş (fiş bas, çekmece aç, ödeme
    /// başlat).
    ///
    /// Kuyruk BULUTTAN ÇEKİLMEZ: kutu kendi komutlarını kendi yerel veritabanında tutar ve işler,
    /// böylece internet kesikken de yazdırma ve çekmece çalışır. Buluta giden şey komut değil,
    /// durum ve sağlık özetidir. Tablo ortak şemada durur ama bulut veritabanında boş kalır
    /// (bkz. ADR.md → Cihaz ve komut tablolarının yeri).
    ///
    /// Teslim garantisi <b>at-least-once + deduplication</b>'dır: aynı <see cref="IdempotencyKey"/>
    /// ile ikinci kez sıraya alma yeni iş üretmez. Bir çalışan işi <see cref="Claim"/> ile kiralar;
    /// kira süresi (lease) dolmuş bir iş yeniden kiralanabilir — bu, işlem ortasında ölen bir
    /// çalışanın işi sonsuza dek kilitlememesi içindir.
    /// </summary>
    public class DeviceCommand : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public Guid? TenantId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        /// <summary>Hedef cihaz. Yönlendirme (hangi yazıcı) üst katmanın kararıdır; kuyruk yalnızca taşır.</summary>
        public Guid DeviceId { get; private set; }

        public DeviceCommandType CommandType { get; private set; }

        /// <summary>
        /// Çağıranın ürettiği tekilleştirme anahtarı. Kiracı kapsamında benzersizdir; aynı anahtarla
        /// ikinci kez sıraya alma yeni iş DEĞİL, var olan işi döndürür.
        /// </summary>
        public string IdempotencyKey { get; private set; }

        /// <summary>Komutun cihazdan bağımsız gövdesi (ör. PrintDocument'ın serileştirilmiş hâli).</summary>
        public string Payload { get; private set; }

        public DeviceCommandStatus Status { get; private set; }

        public int AttemptCount { get; private set; }

        /// <summary>Bu andan önce iş yeniden denenmez (üstel backoff). Pending işler için doludur.</summary>
        public DateTime? NextAttemptAt { get; private set; }

        /// <summary>Kira bitiş anı. Geçmişse iş, <see cref="Claim"/> ile başka bir çalışan tarafından alınabilir.</summary>
        public DateTime? LeaseExpiresAt { get; private set; }

        /// <summary>Kirayı elinde tutan çalışanın kimliği; tamamlama/başarısızlık bildirimi yalnızca ondan kabul edilir.</summary>
        public string? LeaseOwner { get; private set; }

        public string? LastError { get; private set; }

        public DateTime? CompletedAt { get; private set; }

        protected DeviceCommand() { }

        public DeviceCommand(
            Guid id,
            Guid organizationUnitId,
            Guid deviceId,
            DeviceCommandType commandType,
            string idempotencyKey,
            string payload,
            DateTime createdAt
        ) : base(id)
        {
            OrganizationUnitId = organizationUnitId;
            DeviceId = deviceId;
            CommandType = commandType;
            IdempotencyKey = Check.NotNullOrWhiteSpace(idempotencyKey, nameof(idempotencyKey), DeviceCommandConsts.MaxIdempotencyKeyLength);
            Payload = Check.NotNull(payload, nameof(payload));

            Status = DeviceCommandStatus.Pending;
            NextAttemptAt = createdAt;
        }

        /// <summary>Bu iş şu anda alınabilir mi (bekliyor ve zamanı gelmiş, ya da kirası düşmüş).</summary>
        public bool IsClaimable(DateTime now)
        {
            if (Status == DeviceCommandStatus.Pending || Status == DeviceCommandStatus.Failed)
            {
                return NextAttemptAt == null || NextAttemptAt <= now;
            }

            // Kirası dolmuş bir iş sahipsiz kalmıştır; başka bir çalışan devralabilir.
            return Status == DeviceCommandStatus.Claimed && LeaseExpiresAt.HasValue && LeaseExpiresAt <= now;
        }

        /// <summary>
        /// İşi kiralar. Kira süresi, işi alan çalışan ölürse işin ne kadar süre kilitli kalacağını
        /// belirler — kısa tutmak "iki çalışan aynı işi alır" riskini, uzun tutmak "iş takılı kalır"
        /// riskini büyütür.
        /// </summary>
        public void Claim(string leaseOwner, DateTime now, TimeSpan leaseDuration)
        {
            if (!IsClaimable(now))
            {
                throw new BusinessException(DevicesErrorCodes.DeviceCommandNotClaimable)
                    .WithData("CommandId", Id)
                    .WithData("Status", Status.ToString());
            }

            Status = DeviceCommandStatus.Claimed;
            LeaseOwner = Check.NotNullOrWhiteSpace(leaseOwner, nameof(leaseOwner));
            LeaseExpiresAt = now.Add(leaseDuration);
            AttemptCount++;
            NextAttemptAt = null;
        }

        /// <summary>
        /// Kirayı uzatır. <see cref="Claim"/> ile karıştırılmamalıdır: yenileme deneme hakkı
        /// TÜKETMEZ. Uzun süren bir komut (ör. ödeme onayını bekleyen ÖKC) kira süresini aşarsa,
        /// iş hâlâ çalışırken başka bir çalışan tarafından devralınabilir hâle gelir — çift
        /// tahsilatın kapıdan girdiği yer tam olarak burasıdır.
        /// </summary>
        public void RenewLease(DateTime now, TimeSpan leaseDuration)
        {
            if (Status != DeviceCommandStatus.Claimed)
            {
                throw new BusinessException(DevicesErrorCodes.DeviceCommandNotRenewable)
                    .WithData("CommandId", Id)
                    .WithData("Status", Status.ToString());
            }

            LeaseExpiresAt = now.Add(leaseDuration);
        }

        /// <summary>
        /// Kirayı bırakır ve işi kuyruğa geri koyar. Kutu kapanırken işlenmekte olan komut için
        /// kullanılır: <see cref="Fail"/> etmek yanlış olurdu, çünkü komut başarısız OLMADI —
        /// hiç denenmedi ya da yarıda kesildi.
        ///
        /// Deneme hakkı da geri verilir. Aksi hâlde her kutu yeniden başlatması bekleyen işlerin
        /// hakkını yerdi ve beş yeniden başlatma, hiç denenmemiş bir fişi dead-letter'a düşürürdü.
        /// </summary>
        public void Release(DateTime now)
        {
            if (Status != DeviceCommandStatus.Claimed)
            {
                throw new BusinessException(DevicesErrorCodes.DeviceCommandNotReleasable)
                    .WithData("CommandId", Id)
                    .WithData("Status", Status.ToString());
            }

            Status = DeviceCommandStatus.Pending;
            LeaseOwner = null;
            LeaseExpiresAt = null;
            NextAttemptAt = now;

            if (AttemptCount > 0)
            {
                AttemptCount--;
            }
        }

        public void Complete(DateTime now)
        {
            EnsureNotTerminal();

            Status = DeviceCommandStatus.Succeeded;
            CompletedAt = now;
            LeaseOwner = null;
            LeaseExpiresAt = null;
            NextAttemptAt = null;
            LastError = null;
        }

        /// <summary>
        /// Kesin başarısızlık: komutun çalışmadığını biliyoruz, güvenle tekrar denenebilir. Deneme
        /// hakkı tükendiyse iş dead-letter'a düşer ve otomatik tekrar durur — sonsuz döngüde bir
        /// cihazı dövmek yerine operatöre görünür olmak tercih edilir.
        /// </summary>
        public void Fail(string error, DateTime now, int maxAttempts, TimeSpan baseBackoff)
        {
            EnsureNotTerminal();

            LastError = error;
            LeaseOwner = null;
            LeaseExpiresAt = null;

            if (AttemptCount >= maxAttempts)
            {
                Status = DeviceCommandStatus.DeadLettered;
                CompletedAt = now;
                NextAttemptAt = null;
                return;
            }

            Status = DeviceCommandStatus.Failed;
            NextAttemptAt = now.Add(CalculateBackoff(baseBackoff, AttemptCount));
        }

        /// <summary>
        /// Belirsiz sonuç: komutun çalışıp çalışmadığını BİLMİYORUZ. Otomatik tekrar edilmez —
        /// ödemede tekrar denemek ikinci bir tahsilat demektir. İş, insan müdahalesi veya sağlayıcı
        /// durum sorgusu ile sonuçlanır (bkz. ADR.md → Hata semantiği).
        /// </summary>
        public void MarkUnknown(string? detail, DateTime now)
        {
            EnsureNotTerminal();

            Status = DeviceCommandStatus.Unknown;
            LastError = detail;
            LeaseOwner = null;
            LeaseExpiresAt = null;
            NextAttemptAt = null;
            CompletedAt = now;
        }

        /// <summary>Belirsiz kalmış bir işi, gerçek sonucu öğrenildikten sonra sonuçlandırır (mutabakat).</summary>
        public void ResolveUnknown(bool succeeded, string? detail, DateTime now)
        {
            if (Status != DeviceCommandStatus.Unknown)
            {
                throw new BusinessException(DevicesErrorCodes.DeviceCommandNotResolvable)
                    .WithData("CommandId", Id)
                    .WithData("Status", Status.ToString());
            }

            Status = succeeded ? DeviceCommandStatus.Succeeded : DeviceCommandStatus.Failed;
            LastError = detail;
            CompletedAt = now;
            NextAttemptAt = null;
        }

        private void EnsureNotTerminal()
        {
            if (Status is DeviceCommandStatus.Succeeded or DeviceCommandStatus.DeadLettered)
            {
                throw new BusinessException(DevicesErrorCodes.DeviceCommandAlreadyCompleted)
                    .WithData("CommandId", Id)
                    .WithData("Status", Status.ToString());
            }
        }

        /// <summary>Üstel backoff: 1., 2., 3. denemeden sonra baz sürenin 1, 2, 4 katı.</summary>
        private static TimeSpan CalculateBackoff(TimeSpan baseBackoff, int attemptCount)
        {
            var multiplier = 1 << Math.Min(attemptCount - 1, 6);
            return TimeSpan.FromTicks(baseBackoff.Ticks * multiplier);
        }
    }

    public static class DeviceCommandConsts
    {
        public const int MaxIdempotencyKeyLength = 128;

        public const int MaxLeaseOwnerLength = 64;

        public const int MaxLastErrorLength = 1024;
    }
}
