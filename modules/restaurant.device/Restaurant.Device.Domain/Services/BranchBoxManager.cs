using Restaurant.Devices.Bootstrap;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using System;
using System.Collections.Generic;
using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Restaurant.Shared.Organizations;
using Volo.Abp.Uow;

namespace Restaurant.Devices.Services
{
    /// <summary>
    /// Şube kutusunun bulut tarafındaki yaşam döngüsü: kayıt, provizyon
    /// (enrollment), sır rotasyonu, iptal ve heartbeat.
    ///
    /// Sırlar ve token'lar **düz metin saklanmaz**; yalnızca SHA-256 hash'leri tutulur ve
    /// karşılaştırma sabit zamanlıdır (bkz. OnboardingTokenManager - AYNI desen). Düz metin
    /// yalnızca üretildiği anda bir kez döner; ikinci kez okunamaz, çünkü veritabanını okuyabilen
    /// birinin sahadaki bir kutuyu provizyonlayabilmesi provizyonun anlamını ortadan kaldırırdı.
    /// </summary>
    public class BranchBoxManager : DomainService, ITransientDependency
    {
        private const int TokenByteLength = 32;

        /// <summary>Enrollment token'ının ömrü: kurulum için bol, unutulmuş bir token'ın açık kapı kalmaması için kısa.</summary>
        public static readonly TimeSpan DefaultEnrollmentTokenLifetime = TimeSpan.FromHours(24);

        private readonly IRepository<BranchBox, Guid> _boxRepository;
        private readonly IRepository<BranchBoxEnrollmentToken, Guid> _tokenRepository;
        private readonly IUnitOfWorkManager _unitOfWorkManager;
        private readonly BranchOperationStateManager _branchOperationStateManager;
        private readonly BranchBoxLifecycleAuditor _lifecycleAuditor;

        public BranchBoxManager(
            IRepository<BranchBox, Guid> boxRepository,
            IRepository<BranchBoxEnrollmentToken, Guid> tokenRepository,
            IUnitOfWorkManager unitOfWorkManager,
            BranchOperationStateManager branchOperationStateManager,
            BranchBoxLifecycleAuditor lifecycleAuditor)
        {
            _boxRepository = boxRepository;
            _tokenRepository = tokenRepository;
            _unitOfWorkManager = unitOfWorkManager;
            _branchOperationStateManager = branchOperationStateManager;
            _lifecycleAuditor = lifecycleAuditor;
        }

        /// <summary>
        /// Şube için kutu kaydı açar. Bir şubede aynı anda birden fazla AKTİF kutu olamaz — kutu o
        /// şubenin tek yazma otoritesidir (bkz. ADR.md); iki kutu aynı şubede aynı siparişleri
        /// kendi yerel veritabanında ayrı ayrı üretirdi. İptal edilmiş kayıtlar bu kontrole
        /// girmez, böylece arızalı kutu yenisiyle değiştirilebilir.
        /// </summary>
        public async Task<BranchBox> CreateAsync(Guid organizationUnitId, string name)
        {
            var existing = await _boxRepository.FirstOrDefaultAsync(b =>
                b.OrganizationUnitId == organizationUnitId && b.Status != BranchBoxStatus.Revoked);

            if (existing != null)
            {
                throw new BusinessException(DevicesErrorCodes.BranchBoxAlreadyExistsForBranch)
                    .WithData("OrganizationUnitId", organizationUnitId)
                    .WithData("ExistingBoxId", existing.Id);
            }

            var box = new BranchBox(GuidGenerator.Create(), organizationUnitId, name);

            return await _boxRepository.InsertAsync(box, autoSave: true);
        }

        /// <summary>
        /// Tek kullanımlık enrollment token'ı üretir. Düz metin YALNIZCA burada döner; saklanan
        /// yalnızca hash'tir.
        ///
        /// <para>
        /// Kutunun daha önce üretilmiş ve kullanılmamış token'ları geçersiz olur: geçerli olan
        /// yalnız son indirilen kurulum dosyasındaki token'dır, eski bir dosyanın token'ı
        /// "süresi dolmuş" hatası alır.
        /// </para>
        /// </summary>
        public async Task<string> IssueEnrollmentTokenAsync(Guid boxId, TimeSpan? lifetime = null)
        {
            var box = await _boxRepository.GetAsync(boxId);

            if (box.Status == BranchBoxStatus.Revoked)
            {
                throw new BusinessException(DevicesErrorCodes.BranchBoxRevoked)
                    .WithData("BoxId", boxId);
            }

            var now = Clock.Now;
            var unused = await _tokenRepository.GetListAsync(t => t.BranchBoxId == boxId && t.UsedAt == null);
            foreach (var previous in unused)
            {
                previous.Expire(now);
                await _tokenRepository.UpdateAsync(previous, autoSave: true);
            }

            var rawToken = GenerateSecret();

            var token = new BranchBoxEnrollmentToken(
                GuidGenerator.Create(),
                box.Id,
                ComputeHash(rawToken),
                Clock.Now.Add(lifetime ?? DefaultEnrollmentTokenLifetime));

            await _tokenRepository.InsertAsync(token, autoSave: true);

            return rawToken;
        }

        /// <summary>
        /// Kutu, elindeki enrollment token'ıyla kendini tanıtır ve karşılığında kalıcı kimlik
        /// sırrını alır. Token tek kullanımlıktır ve burada tüketilir.
        /// </summary>
        public async Task<(BranchBox Box, string Credential)> EnrollAsync(Guid boxId, string rawToken)
        {
            var box = await _boxRepository.GetAsync(boxId);
            var now = Clock.Now;

            var tokens = await _tokenRepository.GetListAsync(t => t.BranchBoxId == boxId && t.UsedAt == null);

            BranchBoxEnrollmentToken? matched = null;
            foreach (var candidate in tokens)
            {
                if (MatchesHash(rawToken, candidate.TokenHash))
                {
                    matched = candidate;
                    break;
                }
            }

            if (matched == null)
            {
                throw new BusinessException(DevicesErrorCodes.EnrollmentTokenInvalid)
                    .WithData("BoxId", boxId);
            }

            matched.MarkUsed(now);
            await _tokenRepository.UpdateAsync(matched, autoSave: true);

            // Kutu Enrolled'da kalır; yazma otoritesini ancak doğrulanmış bir başlangıç
            // aktarımından sonra geçişle devralır.
            var credential = GenerateSecret();
            box.CompleteEnrollment(ComputeHash(credential), now);
            await _boxRepository.UpdateAsync(box, autoSave: true);

            return (box, credential);
        }

        /// <summary>
        /// Kutunun kimlik sırrını doğrular.
        ///
        /// <para>
        /// <paramref name="access"/> varsayılan olarak <see cref="BranchBoxAccessLevel.Active"/>'dir;
        /// böylece yeni bir uç nokta kazara gevşek seviyeye düşmez. Bootstrap paketini
        /// indiren uçlar <see cref="BranchBoxAccessLevel.Connectable"/> ister — kutu o sırada
        /// tanım gereği henüz <c>Active</c> değildir.
        /// </para>
        /// </summary>
        public async Task<bool> ValidateCredentialAsync(
            Guid boxId,
            string credential,
            BranchBoxAccessLevel access = BranchBoxAccessLevel.Active)
        {
            var box = await _boxRepository.FindAsync(boxId);

            if (box?.CredentialHash == null || !box.Status.Satisfies(access))
            {
                return false;
            }

            return MatchesHash(credential, box.CredentialHash);
        }

        /* ========================================
         * BAŞLANGIÇ AKTARIMI ve AKTİVASYON
         * ======================================== */

        /// <summary>Başlangıç paketinin indirilmesi/uygulanması başladı veya kesintiden sonra devam ediyor.</summary>
        public async Task<BranchBox> BeginBootstrapAsync(Guid boxId)
        {
            var box = await _boxRepository.GetAsync(boxId);

            box.BeginBootstrap(Clock.Now);

            return await _boxRepository.UpdateAsync(box, autoSave: true);
        }

        /// <summary>
        /// Zorunlu bölümler uygulandı ve doğrulamalar geçti. Yazma otoritesi HÂLÂ buluttadır;
        /// devir <see cref="ActivateAsync"/> ile ayrıca yapılır.
        /// </summary>
        public async Task<BranchBox> MarkBootstrapReadyAsync(Guid boxId)
        {
            var box = await _boxRepository.GetAsync(boxId);

            box.MarkBootstrapReady(Clock.Now);

            return await _boxRepository.UpdateAsync(box, autoSave: true);
        }

        /// <summary>
        /// Başlangıç aktarımı başarısız oldu.
        ///
        /// <para>
        /// <b>Kendi iş biriminde yazar.</b> Bu metot tanım gereği bir hata yolundan çağrılır ve
        /// çağıran neredeyse her zaman ardından istisna fırlatır; çağıranın iş birimine yazsaydı
        /// kayıt geri alınır, kutu sonsuza dek <c>Syncing</c> görünür ve hata hiçbir yerde
        /// görünmezdi (bkz. CLAUDE.md → "İstisna atan yolda yazılan sayaç/denetim kaydı geri
        /// alınır"). Testler bunu göstermez: test host'ları transaction'ı kapatır.
        /// </para>
        /// </summary>
        public async Task MarkBootstrapFailedAsync(Guid boxId, string failureCode)
        {
            using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);

            var box = await _boxRepository.GetAsync(boxId);

            box.MarkBootstrapFailed(failureCode, Clock.Now);
            await _boxRepository.UpdateAsync(box, autoSave: true);

            await uow.CompleteAsync();
        }

        /// <summary>
        /// Şubenin yazma otoritesini kutuya geçirir. Bu, enrollment'ın devamı
        /// değil AYRI ve atomik bir operasyondur: yalnız <c>Ready</c> durumundaki, yani başlangıç
        /// paketi uygulanıp doğrulanmış bir kutu aktive edilebilir.
        ///
        /// <para>
        /// Reddediliş durumu DEĞİŞTİRMEZ — kutu <c>Ready</c> ise orada, değilse olduğu yerde
        /// kalır; reddedilen deneme de <see cref="BranchBoxLifecycleAuditor"/>
        /// ile kendi iş biriminde ize yazılır.
        /// </para>
        /// </summary>
        /// <param name="activation">
        /// Kendiliğinden aktivasyonda denetim kaydının tarafı ve kişisi buradan gelir
        /// (<see cref="BranchBoxActivationContext"/>); verilmezse oturumdaki kullanıcının eylemidir.
        /// </param>
        public async Task<BranchBox> ActivateAsync(
            Guid boxId,
            Guid? cutoverAuthorizationId = null,
            Guid? bootstrapPackageId = null,
            BranchBoxActivationContext? activation = null)
        {
            var box = await _boxRepository.GetAsync(boxId);

            if (box.Status != BranchBoxStatus.Ready)
            {
                // Genel geçiş hatasından AYRI bir kod: yönetim ekranı "neden aktive edemiyorum"
                // sorusuna "önce bootstrap" diye cevap verebilmeli.
                throw await RejectAsync(
                    box,
                    BranchBoxLifecycleOperation.Activate,
                    new BusinessException(DevicesErrorCodes.BranchBoxNotReadyForActivation)
                        .WithData("BoxId", boxId)
                        .WithData("Status", box.Status.ToString()),
                    reason: null,
                    activation);
            }

            box.Activate(Clock.Now);

            // Yazma otoritesi kutuya geçtiği anda cutover kilidi kalkar; ikisi aynı
            // iş biriminde. Ayrı yapılsaydı ya kutu Active iken şube kilitli kalır (bulut replay'i
            // dâhil hiçbir yazım geçmez) ya da kilit kalkar ama aktivasyon geri alınır ve şube iki
            // yazarlı bir ara duruma düşerdi. Kilit başka bir kutuya aitse aktivasyon reddedilir.
            await _branchOperationStateManager.ReleaseCutoverLockAsync(box.OrganizationUnitId, box.Id);

            // "Şubenin sahibi kim" AYNI iş biriminde yazılır. Kurtarma bekleyen şubede burası
            // reddeder: önceki kutu hâlâ satıyor olabilir.
            try
            {
                await _branchOperationStateManager.AssignBranchAuthorityAsync(box.OrganizationUnitId, box.Id);
            }
            catch (BusinessException exception)
            {
                throw await RejectAsync(box, BranchBoxLifecycleOperation.Activate, exception, reason: null, activation);
            }

            var activated = await _boxRepository.UpdateAsync(box, autoSave: true);

            // İz, eylemin DAYANDIĞI onayı ve paketi de taşır: "bu geçişe kim,
            // hangi izinle karar verdi" sorusu tek satırdan cevaplanabilmeli.
            await _lifecycleAuditor.RecordSuccessAsync(
                box.TenantId,
                box.OrganizationUnitId,
                box.Id,
                BranchBoxLifecycleOperation.Activate,
                reason: null,
                cutoverAuthorizationId,
                bootstrapPackageId,
                activation);

            return activated;
        }

        /// <summary>
        /// Aktivasyon denemesi düştü; sebep kutu kaydına yazılır, kutu <c>Ready</c>'de kalır.
        /// Kutu artık <c>Ready</c> değilse (ör. eşzamanlı deneme onu aktive etti) hiçbir şey
        /// yazılmaz ve <c>false</c> döner.
        ///
        /// <para>
        /// <b>Kendi iş biriminde yazar</b> (<see cref="MarkBootstrapFailedAsync"/> ile aynı gerekçe):
        /// çağıran bir hata yolundadır ve aktivasyonun iş birimi geri alınmıştır.
        /// </para>
        /// </summary>
        public async Task<bool> RecordActivationFailureAsync(Guid boxId, string failureCode)
        {
            using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);

            var box = await _boxRepository.GetAsync(boxId);

            if (box.Status != BranchBoxStatus.Ready)
            {
                return false;
            }

            box.RecordActivationFailure(failureCode);
            await _boxRepository.UpdateAsync(box, autoSave: true);

            await uow.CompleteAsync();

            return true;
        }

        /// <summary>
        /// Kurtarmayı tamamlar: şubenin bulut yazması yeniden açılır ve yeni bir
        /// kutu aktive edilebilir hâle gelir.
        ///
        /// <para>
        /// Acil iptalden AYRI ve denetlenen bir işlem olması bilinçli: "kutu gerçekten durdu mu,
        /// askıdaki satışları geldi mi" sorusunu yalnız insan cevaplayabilir. Otomatik açmak,
        /// hâlâ satan bir kutunun yanına ikinci yazarı koymak olurdu.
        /// </para>
        /// </summary>
        public async Task CompleteRecoveryAsync(Guid boxId, string reason)
        {
            EnsureReasonProvided(reason);

            var box = await _boxRepository.GetAsync(boxId);

            try
            {
                await _branchOperationStateManager.CompleteRecoveryAsync(box.OrganizationUnitId);
            }
            catch (BusinessException exception)
            {
                throw await RejectAsync(box, BranchBoxLifecycleOperation.CompleteRecovery, exception, reason);
            }

            await _lifecycleAuditor.RecordSuccessAsync(
                box.TenantId, box.OrganizationUnitId, box.Id, BranchBoxLifecycleOperation.CompleteRecovery, reason);
        }

        /// <summary>Sır rotasyonu; yeni düz metin bir kez döner, eski sır anında geçersizleşir.</summary>
        public async Task<string> RotateCredentialAsync(Guid boxId)
        {
            var box = await _boxRepository.GetAsync(boxId);

            var credential = GenerateSecret();
            box.RotateCredential(ComputeHash(credential), Clock.Now);

            await _boxRepository.UpdateAsync(box, autoSave: true);

            return credential;
        }

        /// <summary>
        /// Kutunun kimliğini iptal eder. Bulut tarafında bu, kutunun bir daha bağlanamaması
        /// demektir; kutu tarafındaki karşılığı açık vardiyayı tamamlayıp kilitlenmektir
        /// (bkz. ADR.md → Kutu kimliği iptali).
        /// </summary>
        public async Task<BranchBox> RevokeAsync(Guid boxId, string reason)
        {
            EnsureReasonProvided(reason);

            var box = await _boxRepository.GetAsync(boxId);

            try
            {
                // Active kutu bu yoldan geçemez; acil iptal ayrı izin ister.
                box.Revoke(reason, Clock.Now);
            }
            catch (BusinessException exception)
            {
                throw await RejectAsync(box, BranchBoxLifecycleOperation.Revoke, exception, reason);
            }

            var revoked = await _boxRepository.UpdateAsync(box, autoSave: true);

            await _lifecycleAuditor.RecordSuccessAsync(
                box.TenantId, box.OrganizationUnitId, box.Id, BranchBoxLifecycleOperation.Revoke, reason);

            return revoked;
        }

        /// <summary>
        /// Acil iptal: aktif kutunun kimliğini kapatır ve şubeyi
        /// <c>RecoveryRequired</c> yapar.
        ///
        /// <para>
        /// <b>Şubenin bulut yazması AÇILMAZ.</b> Kutu açık iş gününü kapatana kadar satmaya devam
        /// edebilir ve askıdaki satışlarını buluta gönderir; bunlar kabul edilir (satış fiilen
        /// yapıldı, reddetmek kasayı ve stoku tutarsız bırakır). Şubenin yeniden
        /// buluttan yönetilebilmesi <see cref="CompleteRecoveryAsync"/> ile, insan onayıyla olur.
        /// </para>
        /// </summary>
        public async Task<BranchBox> EmergencyRevokeAsync(Guid boxId, string reason)
        {
            EnsureReasonProvided(reason);

            var box = await _boxRepository.GetAsync(boxId);

            box.EmergencyRevoke(reason, Clock.Now);

            // Kutu iptal edilirken şube kurtarma bekler hâle gelir; ikisi AYNI iş biriminde.
            // Ayrı yapılsaydı kimliği iptal edilmiş ama buluta açılmış bir şube kalabilirdi.
            await _branchOperationStateManager.RequireRecoveryAsync(box.OrganizationUnitId, reason);

            var revoked = await _boxRepository.UpdateAsync(box, autoSave: true);

            await _lifecycleAuditor.RecordSuccessAsync(
                box.TenantId, box.OrganizationUnitId, box.Id, BranchBoxLifecycleOperation.EmergencyRevoke, reason);

            return revoked;
        }

        /// <summary>
        /// Gerekçe zorunludur. Boş gerekçe entity'de de reddedilirdi, ama hata
        /// <c>ArgumentException</c> olurdu; burada iş hatasına çeviriyoruz ki istemci
        /// lokalize bir mesaj görsün.
        /// </summary>
        private static void EnsureReasonProvided(string reason)
        {
            if (string.IsNullOrWhiteSpace(reason))
            {
                throw new BusinessException(DevicesErrorCodes.BranchBoxReasonRequired);
            }
        }

        /// <summary>
        /// Reddedilen denemeyi ize yazar ve istisnayı geri döner (çağıran <c>throw</c> eder).
        /// Denetim satırı <see cref="BranchBoxLifecycleAuditor"/> içinde KENDİ iş biriminde
        /// yazıldığı için istisnanın geri alması onu yutmaz.
        /// </summary>
        private async Task<BusinessException> RejectAsync(
            BranchBox box,
            BranchBoxLifecycleOperation operation,
            BusinessException exception,
            string? reason,
            BranchBoxActivationContext? activation = null)
        {
            await _lifecycleAuditor.RecordRejectionAsync(
                box.TenantId,
                box.OrganizationUnitId,
                box.Id,
                operation,
                exception.Code ?? string.Empty,
                reason,
                activation: activation);

            return exception;
        }

        /// <summary>
        /// Kutunun sağlık bildirimi. Heartbeat, komut TAŞIMAZ: kuyruk kutudadır ve buluttan
        /// çekilmez (bkz. ADR.md). Buraya gelen yalnızca durumdur.
        /// </summary>
        public async Task<BranchBox> RecordHeartbeatAsync(
            Guid boxId,
            string? version,
            string? operatingSystem,
            int queueDepth,
            int terminalCount,
            string? lastErrorSummary,
            DateTime? catalogVersion = null,
            DateTime? catalogLastSuccessAt = null,
            DateTime? catalogLastAttemptAt = null,
            long? catalogAgeSeconds = null,
            bool isCatalogStale = false,
            int catalogConsecutiveFailureCount = 0,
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
            var box = await _boxRepository.GetAsync(boxId);

            box.RecordHeartbeat(
                Clock.Now,
                version,
                operatingSystem,
                queueDepth,
                terminalCount,
                lastErrorSummary,
                catalogVersion,
                catalogLastSuccessAt,
                catalogLastAttemptAt,
                catalogAgeSeconds,
                isCatalogStale,
                catalogConsecutiveFailureCount,
                pendingSyncCommandCount,
                oldestPendingSyncCommandAgeSeconds,
                deadLetteredSyncCommandCount,
                lastCommandSyncSuccessAt,
                clockStatus,
                clockLastSynchronizedAt,
                clockDriftMilliseconds,
                clockRoundTripMilliseconds,
                clockBackwardJumpCount,
                clockLastBackwardJumpAt,
                terminalClockWarningCount,
                bootstrap,
                lanAddresses,
                lanPort);

            return await _boxRepository.UpdateAsync(box, autoSave: true);
        }

        /// <summary>Merkezdeki sağlık görünümü için: kutu çevrimiçi mi ve kuyruğu ne kadar derin.</summary>
        public async Task<bool> IsOnlineAsync(Guid boxId, TimeSpan? threshold = null)
        {
            var box = await _boxRepository.GetAsync(boxId);

            return box.IsOnline(Clock.Now, threshold ?? BranchBoxConsts.DefaultOfflineThreshold);
        }

        private static string GenerateSecret()
        {
            return Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenByteLength));
        }

        private static string ComputeHash(string raw)
        {
            return Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));
        }

        /// <summary>Sabit zamanlı karşılaştırma - hash'in kaçıncı byte'ında ayrıştığı süreden okunamasın.</summary>
        private static bool MatchesHash(string raw, string storedHash)
        {
            Span<byte> storedBytes = stackalloc byte[SHA256.HashSizeInBytes];
            if (!Convert.TryFromBase64String(storedHash, storedBytes, out var written)
                || written != SHA256.HashSizeInBytes)
            {
                return false;
            }

            Span<byte> candidateBytes = stackalloc byte[SHA256.HashSizeInBytes];
            SHA256.HashData(Encoding.UTF8.GetBytes(raw ?? string.Empty), candidateBytes);

            return CryptographicOperations.FixedTimeEquals(storedBytes, candidateBytes);
        }
    }

    /// <summary>
    /// Aktivasyonu kim yaptı. Host'un eylemi oturumdaki kullanıcıdır. Kendiliğinden aktivasyonda
    /// (aktarım tamamlanınca bulut yapar) oturum kutunundur; denetim kaydına taraf <c>Machine</c>
    /// ve kişi olarak geçişi başlatan host kullanıcısı yazılır.
    /// </summary>
    public sealed class BranchBoxActivationContext
    {
        private BranchBoxActivationContext(bool isAutomatic, Guid? initiatedByUserId)
        {
            IsAutomatic = isAutomatic;
            InitiatedByUserId = initiatedByUserId;
        }

        public bool IsAutomatic { get; }

        /// <summary>Geçişi başlatan host kullanıcısı; yalnız kendiliğinden aktivasyonda anlamlıdır.</summary>
        public Guid? InitiatedByUserId { get; }

        public static BranchBoxActivationContext Manual { get; } = new(false, null);

        public static BranchBoxActivationContext Automatic(Guid? initiatedByUserId) => new(true, initiatedByUserId);
    }
}
