using Microsoft.AspNetCore.Authorization;
using Restaurant.Devices.ChannelHealth;
using Restaurant.Devices.Dtos;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using Restaurant.Devices.Permissions;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Auditing;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Devices.Services
{
    /// <summary>
    /// Şube kutusunun <b>kiracı</b> yüzeyi.
    ///
    /// <para>
    /// Kiracı kendi kutusunu GÖRÜR; kurulum, provizyon, teşhis ve geçişin yürütülmesi host
    /// tarafındadır (<see cref="HostBranchBoxAppService"/>). Ayrım <b>sonucu kim taşıyor</b>
    /// eksenindedir: kutuyu kuran ve arızayı çözen taraf host, şubenin yazmaya kapanmasının bedelini
    /// ödeyen taraf kiracı. Kiracının tek yazma yetkisi geçiş ONAYIdır ve Sync modülündedir
    /// (<c>CutoverAuthorizationAppService</c>).
    /// </para>
    ///
    /// <para>
    /// Kutunun KENDİ çağırdığı uçlar (<see cref="EnrollAsync"/>, <see cref="HeartbeatAsync"/>) burada
    /// kalır: çağıran makinedir, kimlik sırrıyla tanınır ve host/kiracı ayrımının dışındadır.
    /// </para>
    /// </summary>
    public class BranchBoxAppService : AppService, IBranchBoxAppService
    {
        private readonly BranchBoxManager _boxManager;
        private readonly IRepository<BranchBox, Guid> _boxRepository;
        private readonly BranchBoxDtoFactory _dtoFactory;
        private readonly IDataFilter _dataFilter;
        private readonly BranchBoxChannelHealthManager _channelHealthManager;
        private readonly IOrganizationUnitScopeProvider _organizationUnitScopeProvider;

        public BranchBoxAppService(
            BranchBoxManager boxManager,
            IRepository<BranchBox, Guid> boxRepository,
            BranchBoxDtoFactory dtoFactory,
            IDataFilter dataFilter,
            BranchBoxChannelHealthManager channelHealthManager,
            IOrganizationUnitScopeProvider organizationUnitScopeProvider)
        {
            _boxManager = boxManager;
            _boxRepository = boxRepository;
            _dtoFactory = dtoFactory;
            _dataFilter = dataFilter;
            _channelHealthManager = channelHealthManager;
            _organizationUnitScopeProvider = organizationUnitScopeProvider;
        }

        /// <summary>
        /// Kiracının kutuları. <b>Kiracı filtresi AÇIK kalır</b>; yalnız şube filtresi kapatılır ki
        /// yönetici aktif şubesini değiştirmeden "hangi şube çevrimdışı" sorusunu cevaplayabilsin.
        /// </summary>
        [Authorize(Policy = DevicesPermissions.BranchBoxes.Default)]
        public async Task<List<BranchBoxDto>> GetListAsync()
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var boxes = await _boxRepository.GetListAsync();

                var dtos = new List<BranchBoxDto>();
                foreach (var box in boxes.OrderBy(b => b.Name))
                {
                    dtos.Add(await CreateDtoAsync(box));
                }

                return dtos;
            }
        }

        [Authorize(Policy = DevicesPermissions.BranchBoxes.Default)]
        public async Task<BranchBoxDto> GetAsync(Guid id)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                return await CreateDtoAsync(await _boxRepository.GetAsync(id));
            }
        }

        /// <summary>
        /// Liste şube filtresi kapalı okunur; terminal adresi şubenin iç ağını gösterdiği için yalnız
        /// kullanıcının erişebildiği şubede doldurulur.
        /// </summary>
        private async Task<BranchBoxDto> CreateDtoAsync(BranchBox box)
        {
            var accessible = await _organizationUnitScopeProvider.IsAccessibleAsync(box.OrganizationUnitId);
            return await _dtoFactory.CreateAsync(box, showTerminalAddresses: accessible);
        }

        /* ========================================
         * KUTUNUN ÇAĞIRDIĞI UÇ NOKTALAR
         * ======================================== */

        /// <summary>
        /// Kutu provizyonu. Kullanıcı izni ARANMAZ — çağıran bir kullanıcı değil, sahadaki kutudur
        /// ve elindeki tek kullanımlık token'la kendini tanıtır. Token yanlışsa veya tüketilmişse
        /// istisna fırlar.
        /// </summary>
        [AllowAnonymous]
        [DisableAuditing]
        public async Task<EnrollBranchBoxResultDto> EnrollAsync(EnrollBranchBoxDto input)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var (box, credential) = await _boxManager.EnrollAsync(input.BoxId, input.EnrollmentToken);

                return new EnrollBranchBoxResultDto
                {
                    BoxId = box.Id,
                    TenantId = box.TenantId,
                    OrganizationUnitId = box.OrganizationUnitId,
                    Credential = credential,
                    // Kutu "provizyonlandım" ile "satabilirim"i ayırt edebilmeli.
                    Status = box.Status
                };
            }
        }

        /// <summary>
        /// Kutunun sağlık bildirimi. Kimlik doğrulama kutu sırrıyla yapılır; sır tutmuyorsa istek
        /// sessizce reddedilir (Accepted=false), istisna fırlatılmaz — kutu bunu bir hata gibi
        /// değil, "bulut beni tanımıyor" sinyali olarak işlemelidir (bkz. ADR.md → revoke).
        /// </summary>
        [AllowAnonymous]
        [DisableAuditing]
        public async Task<BranchBoxHeartbeatResultDto> HeartbeatAsync(BranchBoxHeartbeatDto input)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var box = await _boxRepository.FindAsync(input.BoxId);

                if (box == null)
                {
                    return NotAccepted(isRevoked: false);
                }

                if (box.Status == BranchBoxStatus.Revoked)
                {
                    // İptal edilmiş kutuya bunu AÇIKÇA söylüyoruz: kutu "ulaşamıyorum" ile
                    // "tanınmıyorum" durumlarını ayırt edebilmeli.
                    return NotAccepted(isRevoked: true);
                }

                // Seviye AÇIKÇA Connectable. Varsayılan (Active) bırakılırsa
                // bootstrap bekleyen kutu (Enrolled/Syncing/Failed) hiç heartbeat gönderemez:
                // entity RecordHeartbeat'te bilerek yalnız EnsureConnectable() istiyor, ama istek
                // entity'ye ulaşmadan burada reddediliyordu. Sonucu iki katmanlı ve sessizdi —
                // aktarım ilerlemesi buluta hiç akmıyor, üstelik kutu aktivasyonu da öğrenemiyordu
                // (aktivasyon kutuya heartbeat CEVABINDAKİ Status ile dönüyor).
                if (!await _boxManager.ValidateCredentialAsync(
                        input.BoxId, input.Credential, BranchBoxAccessLevel.Connectable))
                {
                    return NotAccepted(isRevoked: false);
                }

                var recorded = await _boxManager.RecordHeartbeatAsync(
                    input.BoxId,
                    input.Version,
                    input.OperatingSystem,
                    input.QueueDepth,
                    input.TerminalCount,
                    input.LastErrorSummary,
                    input.CatalogVersion,
                    input.CatalogLastSuccessAt,
                    input.CatalogLastAttemptAt,
                    input.CatalogAgeSeconds,
                    input.IsCatalogStale,
                    input.CatalogConsecutiveFailureCount,
                    input.PendingSyncCommandCount,
                    input.OldestPendingSyncCommandAgeSeconds,
                    input.DeadLetteredSyncCommandCount,
                    input.LastCommandSyncSuccessAt,
                    input.ClockStatus,
                    input.ClockLastSynchronizedAt,
                    input.ClockDriftMilliseconds,
                    input.ClockRoundTripMilliseconds,
                    input.ClockBackwardJumpCount,
                    input.ClockLastBackwardJumpAt,
                    input.TerminalClockWarningCount,

                    // Aktarım telemetrisi göndermeyen eski kutu bu bölümü göndermez; null geçerli
                    // bir durumdur ve heartbeat yine kabul edilir.
                    input.Bootstrap,
                    input.LanAddresses,
                    input.LanPort);

                // Kanal projeksiyonu AYNI iş biriminde yazılır: düz alanlar
                // kaydedilip kanal satırları kaydedilmeseydi iki görünüm birbirini tutmazdı.
                // Raporsuz (eski sürüm) heartbeat düz alanlardan türetilir.
                await _channelHealthManager.RecordHeartbeatAsync(
                    recorded, input.ProtocolVersion, input.Channels);

                return new BranchBoxHeartbeatResultDto
                {
                    Accepted = true,
                    IsRevoked = false,
                    ServerTime = Clock.Now,

                    // Aktivasyon bulutta yapılır; kutunun bunu öğrendiği düzenli
                    // kanal budur. Heartbeat durumu DEĞİŞTİRMEZ, yalnız bildirir.
                    Status = box.Status
                };
            }
        }

        private BranchBoxHeartbeatResultDto NotAccepted(bool isRevoked)
        {
            return new BranchBoxHeartbeatResultDto
            {
                Accepted = false,
                IsRevoked = isRevoked,
                ServerTime = Clock.Now
            };
        }
    }
}
