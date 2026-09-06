using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using System;
using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;

namespace Restaurant.Devices.Services
{
    /// <summary>
    /// bkz. REST-281 - şube kutusunun bulut tarafındaki yaşam döngüsü: kayıt, provizyon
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

        public BranchBoxManager(
            IRepository<BranchBox, Guid> boxRepository,
            IRepository<BranchBoxEnrollmentToken, Guid> tokenRepository)
        {
            _boxRepository = boxRepository;
            _tokenRepository = tokenRepository;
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
        /// </summary>
        public async Task<string> IssueEnrollmentTokenAsync(Guid boxId, TimeSpan? lifetime = null)
        {
            var box = await _boxRepository.GetAsync(boxId);

            if (box.Status == BranchBoxStatus.Revoked)
            {
                throw new BusinessException(DevicesErrorCodes.BranchBoxRevoked)
                    .WithData("BoxId", boxId);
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

            var credential = GenerateSecret();
            box.CompleteEnrollment(ComputeHash(credential), now);
            await _boxRepository.UpdateAsync(box, autoSave: true);

            return (box, credential);
        }

        /// <summary>Kutunun kimlik sırrını doğrular. Aktif olmayan kutu asla doğrulanmaz.</summary>
        public async Task<bool> ValidateCredentialAsync(Guid boxId, string credential)
        {
            var box = await _boxRepository.FindAsync(boxId);

            if (box is not { Status: BranchBoxStatus.Active } || box.CredentialHash == null)
            {
                return false;
            }

            return MatchesHash(credential, box.CredentialHash);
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
            var box = await _boxRepository.GetAsync(boxId);

            box.Revoke(reason, Clock.Now);

            return await _boxRepository.UpdateAsync(box, autoSave: true);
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
            int terminalClockWarningCount = 0)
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
                terminalClockWarningCount);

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
}
