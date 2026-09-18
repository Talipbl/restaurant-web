using Microsoft.AspNetCore.Authorization;
using Restaurant.Devices.ChannelHealth;
using Restaurant.Devices.Dtos;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using Restaurant.Devices.Rollout;
using Restaurant.Shared.Organizations;
using System;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Volo.Abp.Auditing;
using Volo.Abp.BlobStoring;
using Volo.Abp.Content;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Settings;
using Volo.Abp.Timing;

namespace Restaurant.Devices.Services
{
    /// <summary>
    /// bkz. REST-331 Faz 2 - kutunun hedef durumu çektiği, paketi indirdiği ve sonucu bildirdiği uçlar.
    ///
    /// <para>
    /// <b>Kapsam kayıttan gelir:</b> kutu, kiracı ve şube isteğin içeriğinden değil kutu kaydından
    /// çözülür; kimlik sırrı doğrulanmadan hiçbir hedef ya da paket dönmez. Tanınmayan ya da
    /// iptal edilmiş kutuya istisna değil "kabul edilmedi" cevabı döner (heartbeat sözleşmesi).
    /// </para>
    ///
    /// <para>
    /// Erişim seviyesi <c>Connectable</c>: aktivasyon bekleyen kutu da güncellenebilmeli —
    /// başlangıç aktarımını bozan bir hatanın düzeltmesi tam da o kutuya gerekir.
    /// </para>
    /// </summary>
    [AllowAnonymous]
    [DisableAuditing]
    public class BranchBoxRolloutAgentAppService : AppService, IBranchBoxRolloutAgentAppService
    {
        private readonly BranchBoxManager _boxManager;
        private readonly BranchBoxRolloutManager _rolloutManager;
        private readonly BranchBoxChannelHealthManager _channelHealthManager;
        private readonly IRepository<BranchBox, Guid> _boxRepository;
        private readonly IRepository<BranchBoxDesiredState, Guid> _desiredStateRepository;
        private readonly IRepository<BranchBoxRelease, Guid> _releaseRepository;
        private readonly IBlobContainer<BranchBoxReleaseContainer> _blobContainer;
        private readonly IDataFilter _dataFilter;

        public BranchBoxRolloutAgentAppService(
            BranchBoxManager boxManager,
            BranchBoxRolloutManager rolloutManager,
            BranchBoxChannelHealthManager channelHealthManager,
            IRepository<BranchBox, Guid> boxRepository,
            IRepository<BranchBoxDesiredState, Guid> desiredStateRepository,
            IRepository<BranchBoxRelease, Guid> releaseRepository,
            IBlobContainer<BranchBoxReleaseContainer> blobContainer,
            IDataFilter dataFilter)
        {
            _boxManager = boxManager;
            _rolloutManager = rolloutManager;
            _channelHealthManager = channelHealthManager;
            _boxRepository = boxRepository;
            _desiredStateRepository = desiredStateRepository;
            _releaseRepository = releaseRepository;
            _blobContainer = blobContainer;
            _dataFilter = dataFilter;
        }

        public async Task<BranchBoxDesiredStateResponseDto> GetDesiredStateAsync(BranchBoxDesiredStateRequestDto input)
        {
            if (input.ProtocolVersion != BranchBoxRolloutConsts.DesiredStateProtocolVersion)
            {
                return NotAccepted(isRevoked: false);
            }

            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var (box, rejected) = await AuthenticateAsync(input.BoxId, input.Credential);
                if (box == null)
                {
                    return NotAccepted(rejected);
                }

                using (CurrentTenant.Change(box.TenantId))
                {
                    var now = Clock.Now;
                    var response = new BranchBoxDesiredStateResponseDto
                    {
                        Accepted = true,
                        ProtocolVersion = BranchBoxRolloutConsts.DesiredStateProtocolVersion,
                        ServerTime = now,
                        ExpiresAt = now + BranchBoxRolloutConsts.DesiredStateValidity,
                        IsEnabled = await SettingProvider.IsTrueAsync(DevicesSettings.RolloutEnabled),
                        MaintenanceWindowStart = await GetTimeSettingAsync(DevicesSettings.RolloutMaintenanceWindowStart, "03:00"),
                        MaintenanceWindowEnd = await GetTimeSettingAsync(DevicesSettings.RolloutMaintenanceWindowEnd, "05:00"),
                        TimeZone = await SettingProvider.GetOrNullAsync(TimingSettingNames.TimeZone) ?? "UTC"
                    };

                    // Kapalı kanal hedef TAŞIMAZ: kutu bayrak kapalıyken bir sürümü indirip
                    // pencereyi beklememeli; bayrak geri alma yoludur.
                    if (!response.IsEnabled)
                    {
                        return response;
                    }

                    // bkz. REST-331 Faz 5 - asgari güvenli sürümün altındaki kutu hedefini çekerken
                    // güvenlik hedefi alır. Filo taraması sırasında çevrimdışı olan ya da sonradan
                    // eski sürümle geri dönen kutu böylece de yakalanır.
                    await _rolloutManager.EnforceMinimumVersionAsync(box);

                    var desired = await _desiredStateRepository.FirstOrDefaultAsync(x => x.BranchBoxId == box.Id);
                    response.Sequence = desired?.Sequence ?? 0;

                    var release = desired?.ReleaseId is { } releaseId
                        ? await _releaseRepository.FindAsync(releaseId)
                        : null;

                    // Hedefin sürümü geri çekilmişse (manager bekleyen hedefleri temizler, ama kuruluma
                    // başlamış kutunun hedefi kalır) paket yeniden verilmez; kutu kurulu sürümde kalır.
                    if (desired is { HasTarget: true } && release is { Status: BranchBoxReleaseStatus.Available })
                    {
                        response.HasTarget = true;
                        response.ReleaseId = release.Id;
                        response.TargetVersion = release.Version;
                        response.PackageSha256 = release.PackageSha256;
                        response.PackageSizeBytes = release.PackageSizeBytes;
                        response.SigningKeyId = release.SigningKeyId;
                        response.IsSecurityRequired = desired.IsSecurityRequired;
                        response.ApplyDeadline = desired.ApplyDeadline;
                    }

                    // bkz. REST-330 - sunulan hedef, yazılım kanalının hedefidir; hedef yoksa temizlenir.
                    await _channelHealthManager.RecordServedTargetAsync(
                        box, BranchBoxChannel.SoftwareRollout, response.HasTarget ? response.TargetVersion : null);

                    return response;
                }
            }
        }

        public async Task<BranchBoxSoftwareUpdateReportResultDto> ReportAsync(BranchBoxSoftwareUpdateReportDto input)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var (box, rejected) = await AuthenticateAsync(input.BoxId, input.Credential);
                if (box == null)
                {
                    return new BranchBoxSoftwareUpdateReportResultDto { Accepted = false, IsRevoked = rejected };
                }

                // Rapor bayraktan BAĞIMSIZ kabul edilir: kanal kurulum sürerken kapatılsa bile
                // sonucun (geri alındı mı) bilinmesi gerekir.
                using (CurrentTenant.Change(box.TenantId))
                {
                    var recorded = await _rolloutManager.RecordBoxReportAsync(
                        box, input.Sequence, input.State, input.ErrorCode);

                    return new BranchBoxSoftwareUpdateReportResultDto { Accepted = true, Recorded = recorded };
                }
            }
        }

        public async Task<IRemoteStreamContent?> GetPackageAsync(Guid boxId, string credential, Guid releaseId)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var (box, _) = await AuthenticateAsync(boxId, credential);
                if (box == null)
                {
                    return null;
                }

                using (CurrentTenant.Change(box.TenantId))
                {
                    if (!await SettingProvider.IsTrueAsync(DevicesSettings.RolloutEnabled))
                    {
                        return null;
                    }

                    var desired = await _desiredStateRepository.FirstOrDefaultAsync(x => x.BranchBoxId == box.Id);
                    if (desired?.ReleaseId != releaseId)
                    {
                        return null;
                    }

                    var release = await _releaseRepository.FindAsync(releaseId);
                    if (release is not { Status: BranchBoxReleaseStatus.Available })
                    {
                        return null;
                    }

                    // Kap kiracısızdır (bkz. DevicesApplicationModule); kiracı bağlamı okumayı etkilemez.
                    var stream = await _blobContainer.GetOrNullAsync(release.BlobName);
                    if (stream == null)
                    {
                        return null;
                    }

                    // Aralık isteği (kaldığı yerden devam) aranabilir akış ister.
                    if (!stream.CanSeek)
                    {
                        var buffered = new MemoryStream();
                        await stream.CopyToAsync(buffered);
                        await stream.DisposeAsync();
                        buffered.Position = 0;
                        stream = buffered;
                    }

                    return new RemoteStreamContent(stream, $"branchbox-{release.Version}.zip", "application/zip");
                }
            }
        }

        /// <summary>
        /// Kutuyu kayıttan bulur ve sırrını doğrular. Dönüş: kutu (başarıda) ya da reddin
        /// iptal kaynaklı olup olmadığı.
        /// </summary>
        private async Task<(BranchBox? Box, bool IsRevoked)> AuthenticateAsync(Guid boxId, string credential)
        {
            var box = await _boxRepository.FindAsync(boxId);
            if (box == null)
            {
                return (null, false);
            }

            if (box.Status == BranchBoxStatus.Revoked)
            {
                return (null, true);
            }

            return await _boxManager.ValidateCredentialAsync(boxId, credential, BranchBoxAccessLevel.Connectable)
                ? (box, false)
                : (null, false);
        }

        private async Task<string> GetTimeSettingAsync(string name, string fallback)
        {
            var value = await SettingProvider.GetOrNullAsync(name);

            return TimeSpan.TryParseExact(value, @"hh\:mm", CultureInfo.InvariantCulture, out _)
                ? value!
                : fallback;
        }

        private BranchBoxDesiredStateResponseDto NotAccepted(bool isRevoked) =>
            new()
            {
                Accepted = false,
                IsRevoked = isRevoked,
                ProtocolVersion = BranchBoxRolloutConsts.DesiredStateProtocolVersion,
                ServerTime = Clock.Now,
                MaintenanceWindowStart = "03:00",
                MaintenanceWindowEnd = "05:00",
                TimeZone = "UTC"
            };
    }
}
