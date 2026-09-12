using Microsoft.AspNetCore.Authorization;
using Restaurant.Devices.Dtos;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using Restaurant.Shared.Organizations;
using Restaurant.Devices.Permissions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Auditing;

namespace Restaurant.Devices.Services
{
    /// <summary>
    /// bkz. REST-281 - şube kutusu kayıt defteri. İş kuralları <see cref="BranchBoxManager"/>
    /// içinde; bu servis ince kalır.
    /// </summary>
    public class BranchBoxAppService : AppService, IBranchBoxAppService
    {
        private readonly BranchBoxManager _boxManager;
        private readonly IRepository<BranchBox, Guid> _boxRepository;
        private readonly IRepository<BranchBoxLifecycleAuditLog, Guid> _lifecycleAuditRepository;
        private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
        private readonly BranchOperationStateManager _branchOperationStateManager;
        private readonly IDataFilter _dataFilter;

        public BranchBoxAppService(
            BranchBoxManager boxManager,
            IRepository<BranchBox, Guid> boxRepository,
            IRepository<BranchBoxLifecycleAuditLog, Guid> lifecycleAuditRepository,
            IRepository<OrganizationUnit, Guid> organizationUnitRepository,
            BranchOperationStateManager branchOperationStateManager,
            IDataFilter dataFilter)
        {
            _boxManager = boxManager;
            _boxRepository = boxRepository;
            _lifecycleAuditRepository = lifecycleAuditRepository;
            _organizationUnitRepository = organizationUnitRepository;
            _branchOperationStateManager = branchOperationStateManager;
            _dataFilter = dataFilter;
        }

        [Authorize(Policy = DevicesPermissions.BranchBoxes.Default)]
        public async Task<List<BranchBoxDto>> GetListAsync()
        {
            // Kutu listesi şubeler ARASI bir yönetim görünümüdür: yönetici aktif şubesini
            // değiştirmeden tüm kutuları görebilmeli, aksi hâlde "hangi şube çevrimdışı" sorusu
            // şube şube dolaşmadan cevaplanamazdı. Kiracı sınırı korunur.
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var boxes = await _boxRepository.GetListAsync();

                var dtos = new List<BranchBoxDto>();
                foreach (var box in boxes.OrderBy(b => b.Name))
                {
                    dtos.Add(await MapToDtoAsync(box));
                }

                return dtos;
            }
        }

        [Authorize(Policy = DevicesPermissions.BranchBoxes.Default)]
        public async Task<BranchBoxDto> GetAsync(Guid id)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                return await MapToDtoAsync(await _boxRepository.GetAsync(id));
            }
        }

        [Authorize(Policy = DevicesPermissions.BranchBoxes.Create)]
        public async Task<BranchBoxDto> CreateAsync(CreateBranchBoxDto input)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var box = await _boxManager.CreateAsync(input.OrganizationUnitId, input.Name);
                return await MapToDtoAsync(box);
            }
        }

        [Authorize(Policy = DevicesPermissions.BranchBoxes.Update)]
        public async Task<BranchBoxDto> UpdateAsync(Guid id, UpdateBranchBoxDto input)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var box = await _boxRepository.GetAsync(id);
                box.SetName(input.Name);
                await _boxRepository.UpdateAsync(box, autoSave: true);

                return await MapToDtoAsync(box);
            }
        }

        [Authorize(Policy = DevicesPermissions.BranchBoxes.ManageCredentials)]
        [DisableAuditing]
        public async Task<BranchBoxSecretDto> IssueEnrollmentTokenAsync(Guid id)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var token = await _boxManager.IssueEnrollmentTokenAsync(id);

                return new BranchBoxSecretDto
                {
                    BoxId = id,
                    Secret = token,
                    ExpiresAt = Clock.Now.Add(BranchBoxManager.DefaultEnrollmentTokenLifetime)
                };
            }
        }

        [Authorize(Policy = DevicesPermissions.BranchBoxes.ManageCredentials)]
        [DisableAuditing]
        public async Task<BranchBoxSecretDto> RotateCredentialAsync(Guid id)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var credential = await _boxManager.RotateCredentialAsync(id);

                return new BranchBoxSecretDto { BoxId = id, Secret = credential };
            }
        }

        [Authorize(Policy = DevicesPermissions.BranchBoxes.Revoke)]
        public async Task<BranchBoxDto> RevokeAsync(Guid id, RevokeBranchBoxDto input)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var box = await _boxManager.RevokeAsync(id, input.Reason);
                return await MapToDtoAsync(box);
            }
        }

        /// <summary>
        /// bkz. REST-319 - şubenin yazma otoritesini kutuya devreder.
        ///
        /// <para>
        /// Denetim kaydı BİLİNÇLİ olarak açıktır (<c>[DisableAuditing]</c> yok): hem başarılı hem
        /// reddedilmiş aktivasyon denemesi, kimin ne zaman denediğiyle birlikte iz bırakmalıdır.
        /// Reddedilen deneme kutunun durumunu değiştirmez, dolayısıyla iz yalnızca ABP'nin istek
        /// denetim kaydında kalır.
        /// </para>
        /// </summary>
        [Authorize(Policy = DevicesPermissions.BranchBoxes.Activate)]
        public async Task<BranchBoxDto> ActivateAsync(Guid id)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var box = await _boxManager.ActivateAsync(id);
                return await MapToDtoAsync(box);
            }
        }

        /// <summary>
        /// bkz. REST-321 - acil iptal. Ayrı izin ister: normal <see cref="RevokeAsync"/> aktif
        /// kutuyu artık kapatamaz.
        /// </summary>
        [Authorize(Policy = DevicesPermissions.BranchBoxes.EmergencyRevoke)]
        public async Task<BranchBoxDto> EmergencyRevokeAsync(Guid id, RevokeBranchBoxDto input)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var box = await _boxManager.EmergencyRevokeAsync(id, input.Reason);
                return await MapToDtoAsync(box);
            }
        }

        /// <summary>bkz. REST-321 - kurtarmayı tamamlar; şubenin bulut yazması ancak burada açılır.</summary>
        [Authorize(Policy = DevicesPermissions.BranchBoxes.CompleteRecovery)]
        public async Task<BranchBoxDto> CompleteRecoveryAsync(Guid id, RevokeBranchBoxDto input)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                await _boxManager.CompleteRecoveryAsync(id, input.Reason);
                return await MapToDtoAsync(await _boxRepository.GetAsync(id));
            }
        }

        /// <summary>
        /// bkz. REST-321 - şubenin sahipliğini değiştiren operasyonların izi. Okuma için
        /// <see cref="DevicesPermissions.BranchBoxes.Default"/> yeterli: iz görünür olmazsa
        /// denetim izi olmanın anlamı kalmaz.
        /// </summary>
        [Authorize(Policy = DevicesPermissions.BranchBoxes.Default)]
        public async Task<List<BranchBoxLifecycleAuditLogDto>> GetLifecycleAuditLogsAsync(Guid id)
        {
            var logs = await _lifecycleAuditRepository.GetListAsync(x => x.BranchBoxId == id);

            return logs
                .OrderByDescending(x => x.CreationTime)
                .Select(ObjectMapper.Map<BranchBoxLifecycleAuditLog, BranchBoxLifecycleAuditLogDto>)
                .ToList();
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
                    // bkz. REST-319 - kutu "provizyonlandım" ile "satabilirim"i ayırt edebilmeli.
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

                // bkz. REST-320 - seviye AÇIKÇA Connectable. Varsayılan (Active) bırakılırsa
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

                await _boxManager.RecordHeartbeatAsync(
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

                    // bkz. REST-320 - eski sürüm kutu bu bölümü göndermez; null geçmek geçerli
                    // bir durumdur ve heartbeat yine kabul edilir (kabul kriteri 2).
                    input.Bootstrap);

                return new BranchBoxHeartbeatResultDto
                {
                    Accepted = true,
                    IsRevoked = false,
                    ServerTime = Clock.Now,

                    // bkz. REST-319 - aktivasyon bulutta yapılır; kutunun bunu öğrendiği düzenli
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

        private async Task<BranchBoxDto> MapToDtoAsync(BranchBox box)
        {
            var dto = ObjectMapper.Map<BranchBox, BranchBoxDto>(box);

            dto.IsOnline = box.IsOnline(Clock.Now, BranchBoxConsts.DefaultOfflineThreshold);

            var organizationUnit = await _organizationUnitRepository.FindAsync(box.OrganizationUnitId);
            dto.OrganizationUnitName = organizationUnit?.DisplayName;

            // bkz. REST-321 - şubenin durumu kutu kaydında DEĞİL BranchOperationState'te. İkisi
            // ayrışabilir (kurtarma bekleyen şube, sahipsiz aktif kutu) ve yönetim ekranı tam da
            // o ayrışmayı görmek zorunda.
            var state = await _branchOperationStateManager.FindAsync(box.OrganizationUnitId);
            dto.IsBranchAuthorityHeld = state?.ActiveBranchBoxId == box.Id;
            dto.IsCutoverLocked = state?.IsCutoverLocked ?? false;
            dto.IsRecoveryRequired = state?.IsRecoveryRequired ?? false;
            dto.RecoveryRequiredAt = state?.RecoveryRequiredAt;
            dto.RecoveryReason = state?.RecoveryReason;

            return dto;
        }
    }
}
