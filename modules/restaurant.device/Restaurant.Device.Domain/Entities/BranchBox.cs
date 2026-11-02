using Restaurant.Devices.Bootstrap;
using Restaurant.Devices.Certificates;
using Restaurant.Devices.Enums;
using Restaurant.Devices.Rollout;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Devices.Entities
{
    /// <summary>
    /// Bir şubede çalışan kutunun (Site Controller) bulut tarafındaki kaydı.
    ///
    /// Sınıf adı bilerek <c>BranchBox</c>'tır, <c>BranchBox</c> değil: kutu host'unun
    /// kök ad alanı <c>Restaurant.BranchBox</c> olduğu için aynı adlı bir tip, kutunun kendi
    /// kodunda sürekli ad çakışması üretirdi.
    ///
    /// Kimlik doğrulama sırrı BURADA DÜZ METİN TUTULMAZ; yalnızca hash'i saklanır
    /// (<see cref="CredentialHash"/>) — <c>UserPin.PinHash</c> ile aynı gerekçe. Sır yalnızca
    /// enrollment ve rotasyon anında bir kez döner, sonra bir daha okunamaz.
    /// </summary>
    public class BranchBox : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public Guid? TenantId { get; set; }

        /// <summary>Kutunun hizmet verdiği şube. Bir kutu tek şubeye aittir (bkz. ADR.md).</summary>
        public Guid OrganizationUnitId { get; set; }

        public string Name { get; private set; }

        public BranchBoxStatus Status { get; private set; }

        /// <summary>Kimlik doğrulama sırrının hash'i. Enrollment tamamlanana kadar null.</summary>
        public string? CredentialHash { get; private set; }

        public DateTime? CredentialSetAt { get; private set; }

        /* ========================================
         * HEARTBEAT ile bildirilen alanlar
         * ======================================== */

        /// <summary>Kutunun çalışan sürümü; asgari desteklenen sürüm kontrolü buna bakar.</summary>
        public string? ReportedVersion { get; private set; }

        public string? OperatingSystem { get; private set; }

        public DateTime? LastSeenAt { get; private set; }

        /// <summary>Kutu içi cihaz komut kuyruğunun derinliği; birikme sağlık göstergesidir.</summary>
        public int LastQueueDepth { get; private set; }

        public int LastTerminalCount { get; private set; }

        public string? LastErrorSummary { get; private set; }

        public DateTime? CatalogVersion { get; private set; }

        public DateTime? CatalogLastSuccessAt { get; private set; }

        public DateTime? CatalogLastAttemptAt { get; private set; }

        public long? CatalogAgeSeconds { get; private set; }

        public bool IsCatalogStale { get; private set; }

        public int CatalogConsecutiveFailureCount { get; private set; }

        public int PendingSyncCommandCount { get; private set; }

        public long? OldestPendingSyncCommandAgeSeconds { get; private set; }

        public int DeadLetteredSyncCommandCount { get; private set; }

        public DateTime? LastCommandSyncSuccessAt { get; private set; }

        public BranchBoxClockStatus ClockStatus { get; private set; }

        public DateTime? ClockLastSynchronizedAt { get; private set; }

        public long? ClockDriftMilliseconds { get; private set; }

        public long? ClockRoundTripMilliseconds { get; private set; }

        public int ClockBackwardJumpCount { get; private set; }

        public DateTime? ClockLastBackwardJumpAt { get; private set; }

        public int TerminalClockWarningCount { get; private set; }

        public DateTime? RevokedAt { get; private set; }

        public string? RevokeReason { get; private set; }

        /// <summary>
        /// İptal ACİL yoldan mı yapıldı. Normal iptal yalnızca aktive edilmemiş
        /// kutuyu kapatır; acil iptal aktif bir kutuyu kapatır ve şubeyi kurtarma bekler hâle
        /// getirir. Yönetim ekranının "şube neden kurtarma bekliyor" sorusu buradan cevaplanır.
        /// </summary>
        public bool IsEmergencyRevoked { get; private set; }

        /* ========================================
         * BAŞLANGIÇ AKTARIMI ve AKTİVASYON
         * ======================================== */

        /// <summary>Şubenin yazma otoritesinin kutuya geçtiği an. Aktivasyon yapılmadıysa null.</summary>
        public DateTime? ActivatedAt { get; private set; }

        /// <summary>
        /// Son başlangıç aktarımı denemesinin başarısızlık sebebi — <b>maskelenmiş hata kodu</b>,
        /// serbest metin veya payload değil (loglarda kişisel veri ve gövde bulunmaz).
        /// Yeni bir deneme başladığında temizlenir.
        /// </summary>
        public string? BootstrapFailureCode { get; private set; }

        /// <summary>Durumun en son değiştiği an; yönetim ekranı "ne zamandır bu durumda" sorusunu buradan cevaplar.</summary>
        public DateTime? BootstrapStateChangedAt { get; private set; }

        /* ----------------------------------------
         * KUTUNUN BİLDİRDİĞİ AKTARIM İLERLEMESİ
         *
         * Yukarıdaki BootstrapFailureCode/BootstrapStateChangedAt bulutun KENDİ durum
         * makinesinden yazılır; buradakiler kutunun heartbeat'iyle gelir. Ayrı tutulmalarının
         * sebebi: kutu koşusu Failed olup yeniden denerken bulut durumu hâlâ Syncing'dir ve
         * ikisini aynı alana yazmak durum makinesini bozardı.
         * ---------------------------------------- */

        public Guid? BootstrapRunPackageId { get; private set; }

        public BranchBoxBootstrapRunStatus? BootstrapRunStatus { get; private set; }

        public int BootstrapRunAppliedSectionCount { get; private set; }

        public long BootstrapRunAppliedRecordCount { get; private set; }

        /// <summary>O an işlenen bölümün ADI; bölüm içeriği veya kişisel veri taşımaz.</summary>
        public string? BootstrapRunCurrentSectionName { get; private set; }

        public DateTime? BootstrapRunStartedAt { get; private set; }

        /// <summary>En son bölümün uygulandığı an; ilerleme durduysa bu değer de durur.</summary>
        public DateTime? BootstrapRunLastAppliedAt { get; private set; }

        /// <summary>Kutudaki paketin kapsadığı son an.</summary>
        public DateTime? BootstrapRunWatermark { get; private set; }

        /// <summary>Kutunun bildirdiği koşu hatasının maskelenmiş kodu.</summary>
        public string? BootstrapRunFailureCode { get; private set; }

        /// <summary>
        /// Kademeli dağıtım halkası. Yeni kutu <see cref="BranchBoxRing.General"/>
        /// doğar: erken halkaya almak (pilot/test şubesi) host'un bilinçli kararıdır.
        /// </summary>
        public BranchBoxRing Ring { get; private set; } = BranchBoxRing.General;

        /// <summary>
        /// Kutunun bildirdiği yerel ağ IPv4 adresleri, virgülle ayrılmış ve kutunun verdiği sırada.
        /// Terminal adresi yönetilen LAN sertifikası yoksa bunlardan kurulur.
        /// </summary>
        public string? ReportedLanAddresses { get; private set; }

        /// <summary>Kutunun terminallere açtığı LAN portu.</summary>
        public int? ReportedLanPort { get; private set; }

        protected BranchBox() { }

        public BranchBox(Guid id, Guid organizationUnitId, string name) : base(id)
        {
            OrganizationUnitId = organizationUnitId;
            SetName(name);
            Status = BranchBoxStatus.Pending;
            Ring = BranchBoxRing.General;
        }

        public void SetName(string name)
        {
            Name = Check.NotNullOrWhiteSpace(name, nameof(name), BranchBoxConsts.MaxNameLength);
        }

        public void SetRing(BranchBoxRing ring)
        {
            if (!Enum.IsDefined(ring))
            {
                throw new ArgumentOutOfRangeException(nameof(ring), ring, null);
            }

            Ring = ring;
        }

        /// <summary>
        /// Enrollment tamamlandığında çağrılır: kutu kimlik sırrını alır ve buluta bağlanabilir
        /// hâle gelir. İptal edilmiş bir kutu yeniden provizyonlanamaz — yeni kutu yeni kayıt
        /// açar; aksi hâlde çalınmış bir kutunun kaydı sessizce diriltilebilirdi.
        ///
        /// <para>
        /// Kutu <c>Enrolled</c>'da kalır: kimliği vardır, ama şubenin yazma otoritesi henüz kutuda
        /// değildir ve başlangıç paketi uygulanıp doğrulanmadan <c>Active</c> olamaz. Aktarımsız
        /// doğrudan aktivasyon yolu yoktur.
        /// </para>
        /// </summary>
        public void CompleteEnrollment(string credentialHash, DateTime now)
        {
            if (Status == BranchBoxStatus.Revoked)
            {
                throw new BusinessException(DevicesErrorCodes.BranchBoxRevoked)
                    .WithData("BoxId", Id);
            }

            CredentialHash = Check.NotNullOrWhiteSpace(credentialHash, nameof(credentialHash));
            CredentialSetAt = now;

            TransitionTo(BranchBoxStatus.Enrolled, now);
        }

        /// <summary>
        /// Başlangıç paketinin indirilmesi/uygulanması başladı. <c>Failed</c>'dan da çağrılabilir —
        /// yeniden deneme idempotenttir ve önceki hata kodu temizlenir. Zaten <c>Syncing</c> ise
        /// çağrı sessizce yutulmaz, geçiş yine kaydedilir (kesintiden sonra devam eden koşu da
        /// bir durum değişikliğidir).
        /// </summary>
        public void BeginBootstrap(DateTime now)
        {
            EnsureTransitionAllowed(BranchBoxStatus.Syncing);

            BootstrapFailureCode = null;
            TransitionTo(BranchBoxStatus.Syncing, now);
        }

        /// <summary>
        /// Zorunlu bölümler uygulandı ve doğrulamalar geçti. Bu, aktivasyon DEĞİLDİR: yazma
        /// otoritesi hâlâ buluttadır.
        /// </summary>
        public void MarkBootstrapReady(DateTime now)
        {
            EnsureTransitionAllowed(BranchBoxStatus.Ready);

            BootstrapFailureCode = null;
            TransitionTo(BranchBoxStatus.Ready, now);
        }

        /// <summary>
        /// Başlangıç aktarımı başarısız ya da geçiş iptal edildi. <paramref name="failureCode"/>
        /// maskelenmiş bir hata kodudur; serbest metin, payload veya kişisel veri taşımaz.
        /// <c>Ready</c>'den de gelinir: iptal paketi geçersiz kıldığı için aktarımı tamamlanmış kutu
        /// da yeni paketle yeniden başlamalıdır.
        /// </summary>
        public void MarkBootstrapFailed(string failureCode, DateTime now)
        {
            EnsureTransitionAllowed(BranchBoxStatus.Failed);

            BootstrapFailureCode = Check.NotNullOrWhiteSpace(
                failureCode, nameof(failureCode), BranchBoxConsts.MaxFailureCodeLength);
            TransitionTo(BranchBoxStatus.Failed, now);
        }

        /// <summary>
        /// Aktivasyon denemesi başarısız: kutu <c>Ready</c>'de kalır ve sebep
        /// <see cref="BootstrapFailureCode"/>'a yazılır ki yönetim ekranı "neden aktive olmadı"
        /// sorusunu cevaplayabilsin. Durum değişmediği için <see cref="BootstrapStateChangedAt"/>
        /// ilerlemez. Başarılı aktivasyon kodu temizler.
        /// </summary>
        public void RecordActivationFailure(string failureCode)
        {
            if (Status != BranchBoxStatus.Ready)
            {
                throw new BusinessException(DevicesErrorCodes.BranchBoxNotReadyForActivation)
                    .WithData("BoxId", Id)
                    .WithData("Status", Status.ToString());
            }

            BootstrapFailureCode = Check.NotNullOrWhiteSpace(
                failureCode, nameof(failureCode), BranchBoxConsts.MaxFailureCodeLength);
        }

        /// <summary>
        /// Şubenin yazma otoritesini kutuya geçirir. Yalnızca <c>Ready</c>'den
        /// gelinir; enrollment cevabı, heartbeat veya paketin inmiş olması tek başına yetmez.
        /// Çağıran tarafın bunu tek ve atomik bir işlemde, audit ile yapması gerekir.
        /// </summary>
        public void Activate(DateTime now)
        {
            EnsureTransitionAllowed(BranchBoxStatus.Active);

            BootstrapFailureCode = null;
            TransitionTo(BranchBoxStatus.Active, now);
            ActivatedAt = now;
        }

        /// <summary>Sır rotasyonu. Eski sır anında geçersizleşir.</summary>
        public void RotateCredential(string credentialHash, DateTime now)
        {
            // Aktivasyon beklerken sırrın süresi dolabilir veya sızabilir; rotasyonu Active'e
            // bağlamak, bootstrap ortasındaki bir kutuyu kurtarılamaz hâle getirirdi.
            EnsureConnectable();

            CredentialHash = Check.NotNullOrWhiteSpace(credentialHash, nameof(credentialHash));
            CredentialSetAt = now;
        }

        /// <summary>
        /// Kimliği iptal eder. Sır de silinir: iptal edilmiş bir kaydın hâlâ doğrulanabilir bir
        /// sırrı tutması, iptalin yarım kalması demektir.
        ///
        /// <para>
        /// <b><c>Active</c> kutu bu yoldan iptal EDİLEMEZ:</b> bulut kaydı iptal olurken kutu satmaya
        /// devam eder (kutu tarafında iptal yalnız yeni iş günü açılmasını engeller), yani müdahale
        /// anında iki yazarlı durum doğar. Aktif kutu <see cref="EmergencyRevoke"/> ile, ayrı izin
        /// ve kurtarma prosedürüyle kapatılır.
        /// </para>
        /// </summary>
        public void Revoke(string reason, DateTime now)
        {
            if (Status == BranchBoxStatus.Active)
            {
                throw new BusinessException(DevicesErrorCodes.BranchBoxActiveRequiresEmergencyRevoke)
                    .WithData("BoxId", Id);
            }

            RevokeCore(reason, now, isEmergency: false);
        }

        /// <summary>
        /// Acil iptal: <c>Active</c> kutu dâhil her durumdan çağrılabilir.
        ///
        /// <para>
        /// <b>Bu tek başına şubeyi durdurmaz.</b> Kutu açık iş gününü kapatana kadar satmaya
        /// devam edebilir ve askıdaki satışlarını buluta gönderir; bunlar kabul edilir (karar:
        /// satış fiilen yapıldı, reddetmek kasayı ve stoku tutarsız bırakır). Şubenin bulut
        /// yazması da kendiliğinden AÇILMAZ — çağıran, şubeyi kurtarma bekler hâle getirmelidir
        /// (bkz. <c>BranchOperationState.RequireRecovery</c>).
        /// </para>
        /// </summary>
        public void EmergencyRevoke(string reason, DateTime now)
        {
            RevokeCore(reason, now, isEmergency: true);
        }

        private void RevokeCore(string reason, DateTime now, bool isEmergency)
        {
            if (Status == BranchBoxStatus.Revoked)
            {
                return;
            }

            Status = BranchBoxStatus.Revoked;
            RevokedAt = now;
            RevokeReason = Check.NotNullOrWhiteSpace(reason, nameof(reason), BranchBoxConsts.MaxReasonLength);
            IsEmergencyRevoked = isEmergency;
            CredentialHash = null;
            CredentialSetAt = null;
        }

        public void RecordHeartbeat(
            DateTime now,
            string? version,
            string? operatingSystem,
            int queueDepth,
            int terminalCount,
            string? lastErrorSummary,
            DateTime? catalogVersion,
            DateTime? catalogLastSuccessAt,
            DateTime? catalogLastAttemptAt,
            long? catalogAgeSeconds,
            bool isCatalogStale,
            int catalogConsecutiveFailureCount,
            int pendingSyncCommandCount = 0,
            long? oldestPendingSyncCommandAgeSeconds = null,
            int deadLetteredSyncCommandCount = 0,
            DateTime? lastCommandSyncSuccessAt = null,
            BranchBoxClockStatus clockStatus = BranchBoxClockStatus.Unsynchronized,
            DateTime? clockLastSynchronizedAt = null,
            long? clockDriftMilliseconds = null,
            long? clockRoundTripMilliseconds = null,
            int clockBackwardJumpCount = 0,
            DateTime? clockLastBackwardJumpAt = null,
            int terminalClockWarningCount = 0,
            BranchBoxBootstrapTelemetry? bootstrap = null,
            IReadOnlyCollection<string>? lanAddresses = null,
            int? lanPort = null)
        {
            // Heartbeat Active'e bağlı DEĞİLDİR: bootstrap sırasındaki kutu da
            // sağlığını ve ilerlemesini bildirmek zorundadır, yoksa yönetim ekranı Syncing/Failed
            // durumundaki bir kutuyu hiç göremez.
            EnsureConnectable();

            LastSeenAt = now;
            ReportedVersion = version;
            OperatingSystem = operatingSystem;
            LastQueueDepth = queueDepth;
            LastTerminalCount = terminalCount;
            LastErrorSummary = lastErrorSummary;
            CatalogVersion = catalogVersion;
            CatalogLastSuccessAt = catalogLastSuccessAt;
            CatalogLastAttemptAt = catalogLastAttemptAt;
            CatalogAgeSeconds = catalogAgeSeconds;
            IsCatalogStale = isCatalogStale;
            CatalogConsecutiveFailureCount = catalogConsecutiveFailureCount;
            PendingSyncCommandCount = pendingSyncCommandCount;
            OldestPendingSyncCommandAgeSeconds = oldestPendingSyncCommandAgeSeconds;
            DeadLetteredSyncCommandCount = deadLetteredSyncCommandCount;
            LastCommandSyncSuccessAt = lastCommandSyncSuccessAt;
            ClockStatus = clockStatus;
            ClockLastSynchronizedAt = clockLastSynchronizedAt;
            ClockDriftMilliseconds = clockDriftMilliseconds;
            ClockRoundTripMilliseconds = clockRoundTripMilliseconds;
            ClockBackwardJumpCount = clockBackwardJumpCount;
            ClockLastBackwardJumpAt = clockLastBackwardJumpAt;
            TerminalClockWarningCount = terminalClockWarningCount;

            // Adres listesini göndermeyen kutu bilinen adresi silmez: null "bilgi yok" demektir.
            if (lanAddresses != null)
            {
                ReportedLanAddresses = JoinLanAddresses(lanAddresses);
                ReportedLanPort = lanPort is > 0 and <= 65535 ? lanPort : null;
            }

            // Eski sürüm kutu bu bölümü hiç göndermez. Null gelmesi "ilerleme
            // yok" DEĞİL "bilgi yok" demektir; en son bilinen ilerlemeyi silmiyoruz, çünkü
            // silmek ekranda aktarımı başa dönmüş gibi gösterirdi.
            if (bootstrap == null)
            {
                return;
            }

            BootstrapRunPackageId = bootstrap.PackageId;
            BootstrapRunStatus = bootstrap.RunStatus;
            BootstrapRunAppliedSectionCount = bootstrap.AppliedSectionCount;
            BootstrapRunAppliedRecordCount = bootstrap.AppliedRecordCount;
            BootstrapRunCurrentSectionName = Truncate(
                bootstrap.CurrentSectionName, BranchBoxConsts.MaxSectionNameLength);
            BootstrapRunStartedAt = bootstrap.StartedAt;
            BootstrapRunLastAppliedAt = bootstrap.LastAppliedAt;
            BootstrapRunWatermark = bootstrap.FinalWatermark;
            BootstrapRunFailureCode = Truncate(
                bootstrap.FailureCode, BranchBoxConsts.MaxFailureCodeLength);
        }

        /// <summary>
        /// Kutunun bildirdiği metin alanları kolon sınırını aşarsa kesilir. Heartbeat bir
        /// doğrulama noktası değil: uzun bir bölüm adı yüzünden bildirimi reddetmek, kutuyu
        /// bulutun gözünde sessizce çevrimdışı yapardı.
        /// </summary>
        /// <summary>Kutunun bildirdiği yerel ağ adresleri, bildirildiği sırada.</summary>
        public IReadOnlyList<string> GetReportedLanAddresses()
        {
            return string.IsNullOrEmpty(ReportedLanAddresses)
                ? Array.Empty<string>()
                : ReportedLanAddresses.Split(',', StringSplitOptions.RemoveEmptyEntries);
        }

        /// <summary>
        /// Yalnız özel ağ IPv4'leri tutulur: terminal adresi olarak genel ya da döngü adresi
        /// göstermek terminali yanlış yere yönlendirir. Kolon sınırını aşacak adres yarım yazılmaz.
        /// </summary>
        private static string? JoinLanAddresses(IReadOnlyCollection<string> addresses)
        {
            var accepted = new List<string>();
            var length = 0;
            foreach (var address in addresses)
            {
                if (accepted.Count == BranchBoxCertificateConsts.MaxReportedLanAddressCount ||
                    !BranchBoxCertificateInspector.IsPrivateLanAddress(address) ||
                    accepted.Contains(address))
                {
                    continue;
                }

                var added = length == 0 ? address.Length : length + 1 + address.Length;
                if (added > BranchBoxCertificateConsts.MaxReportedLanAddressesLength)
                {
                    break;
                }

                accepted.Add(address);
                length = added;
            }

            return accepted.Count == 0 ? null : string.Join(",", accepted);
        }

        private static string? Truncate(string? value, int maximumLength)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            return value.Length <= maximumLength ? value : value[..maximumLength];
        }

        /// <summary>
        /// Kutu "çevrimiçi" mi. Heartbeat'in kesilmesi kutunun BOZUK olduğu anlamına gelmez —
        /// internet kesikken kutu satışa devam eder ve merkezde yalnızca Offline görünür
        /// (bkz. ADR.md → "İnternet yok" ile "kutuya ulaşılamıyor" ayrımı).
        /// </summary>
        public bool IsOnline(DateTime now, TimeSpan threshold)
        {
            return LastSeenAt.HasValue && now - LastSeenAt.Value <= threshold;
        }

        /// <summary>
        /// Şubenin yazma otoritesi kutuda mı. Satış ve komut gönderimi bunu ister.
        /// </summary>
        private void EnsureActive()
        {
            if (Status != BranchBoxStatus.Active)
            {
                throw new BusinessException(DevicesErrorCodes.BranchBoxNotActive)
                    .WithData("BoxId", Id)
                    .WithData("Status", Status.ToString());
            }
        }

        /// <summary>
        /// Kutu kimliği geçerli ve buluta bağlanabilir mi. Heartbeat, bootstrap
        /// paketi ve sır rotasyonu bunu ister; yazma otoritesi ARANMAZ.
        /// </summary>
        private void EnsureConnectable()
        {
            if (!Status.IsConnectable())
            {
                throw new BusinessException(DevicesErrorCodes.BranchBoxNotConnectable)
                    .WithData("BoxId", Id)
                    .WithData("Status", Status.ToString());
            }
        }

        /// <summary>
        /// Geçerli durum geçişleri. Tablo bilinçli olarak TEK yerdedir: her geçişi kendi
        /// metodunda ayrı ayrı kontrol etmek, zamanla birbirini tutmayan kurallar üretir.
        ///
        /// <para>
        /// <c>Revoked</c> hiçbir geçişin hedefi veya kaynağı değildir — iptal kalıcıdır ve
        /// <see cref="Revoke"/> üzerinden, bu tablodan bağımsız yapılır (çalınan bir kutu
        /// hangi durumda olursa olsun iptal edilebilmelidir).
        /// </para>
        /// </summary>
        private void EnsureTransitionAllowed(BranchBoxStatus target)
        {
            if (Status == BranchBoxStatus.Revoked)
            {
                throw new BusinessException(DevicesErrorCodes.BranchBoxRevoked)
                    .WithData("BoxId", Id);
            }

            var allowed = target switch
            {
                // Bootstrap'a Enrolled'dan girilir, Failed'dan yeniden denenir, Syncing'den
                // kesinti sonrası devam edilir.
                BranchBoxStatus.Syncing => Status.IsBootstrapping(),

                // Ready'ye yalnız fiilen aktarım yapılmış bir koşudan gelinir.
                BranchBoxStatus.Ready => Status == BranchBoxStatus.Syncing,

                // Failed devam eden bir koşunun sonucudur ya da geçiş iptalidir; iptal Ready'deki
                // kutunun paketini de geçersiz kılar.
                BranchBoxStatus.Failed => Status is BranchBoxStatus.Syncing or BranchBoxStatus.Ready,

                // Yazma otoritesi YALNIZ doğrulanmış bir Ready'den devralınır.
                BranchBoxStatus.Active => Status == BranchBoxStatus.Ready,

                _ => false
            };

            if (!allowed)
            {
                throw new BusinessException(DevicesErrorCodes.BranchBoxInvalidStateTransition)
                    .WithData("BoxId", Id)
                    .WithData("Status", Status.ToString())
                    .WithData("Target", target.ToString());
            }
        }

        private void TransitionTo(BranchBoxStatus target, DateTime now)
        {
            Status = target;
            BootstrapStateChangedAt = now;
        }
    }

    public static class BranchBoxConsts
    {
        public const int MaxNameLength = 128;

        public const int MaxReasonLength = 512;

        public const int MaxVersionLength = 32;

        public const int MaxOperatingSystemLength = 128;

        public const int MaxErrorSummaryLength = 1024;

        /// <summary>Maskelenmiş bootstrap hata kodu; serbest metin için değil.</summary>
        public const int MaxFailureCodeLength = 128;

        /// <summary>
        /// Kutunun bildirdiği bölüm adı. Sync tarafındaki
        /// <c>BootstrapRunConsts.MaxSectionNameLength</c> ile aynı; iki modül birbirini bilmediği
        /// için sabit burada da tanımlı.
        /// </summary>
        public const int MaxSectionNameLength = 128;

        public const int MaxDriverKeyLength = 64;

        public const int MaxConnectionInfoLength = 512;

        /// <summary>Bu süre boyunca heartbeat gelmezse kutu merkezde Offline görünür.</summary>
        public static readonly TimeSpan DefaultOfflineThreshold = TimeSpan.FromMinutes(3);
    }
}
