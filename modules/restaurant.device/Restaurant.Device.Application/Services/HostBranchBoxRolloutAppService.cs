using Microsoft.AspNetCore.Authorization;
using Restaurant.Devices.Dtos;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Permissions;
using Restaurant.Devices.Rollout;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.BlobStoring;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Devices.Services
{
    /// <summary>
    /// Filo sürümlerinin host yüzeyi. Kural manager'da
    /// (<see cref="BranchBoxRolloutManager"/>); burası paketi okur, doğrular ve saklar.
    /// </summary>
    [Authorize(Policy = DevicesPermissions.HostBranchBoxRollouts.Default)]
    public class HostBranchBoxReleaseAppService : AppService, IHostBranchBoxReleaseAppService
    {
        private readonly BranchBoxRolloutManager _rolloutManager;
        private readonly BranchBoxInstallerPackageReader _packageReader;
        private readonly IRepository<BranchBoxRelease, Guid> _releaseRepository;
        private readonly IBlobContainer<BranchBoxReleaseContainer> _blobContainer;

        public HostBranchBoxReleaseAppService(
            BranchBoxRolloutManager rolloutManager,
            BranchBoxInstallerPackageReader packageReader,
            IRepository<BranchBoxRelease, Guid> releaseRepository,
            IBlobContainer<BranchBoxReleaseContainer> blobContainer)
        {
            _rolloutManager = rolloutManager;
            _packageReader = packageReader;
            _releaseRepository = releaseRepository;
            _blobContainer = blobContainer;
        }

        public async Task<List<BranchBoxReleaseDto>> GetListAsync()
        {
            var releases = await _releaseRepository.GetListAsync();

            return releases
                .OrderByDescending(x => x.CreationTime)
                .Select(x => ObjectMapper.Map<BranchBoxRelease, BranchBoxReleaseDto>(x))
                .ToList();
        }

        public async Task<BranchBoxReleaseDto> GetAsync(Guid id)
        {
            return ObjectMapper.Map<BranchBoxRelease, BranchBoxReleaseDto>(await _releaseRepository.GetAsync(id));
        }

        /// <summary>
        /// Paketi doğrular, saklar ve kaydeder. Sıra bilinçli: sürüm tekilliği blob yazılmadan
        /// ÖNCE sınanır ki reddedilecek bir yükleme yetim blob bırakmasın; yarışı yine de
        /// tekil index yakalar.
        /// </summary>
        [Authorize(Policy = DevicesPermissions.HostBranchBoxRollouts.ManageReleases)]
        public async Task<BranchBoxReleaseDto> UploadAsync(UploadBranchBoxReleaseDto input)
        {
            await using var source = input.Package.GetStream();
            var uploaded = await _packageReader.ReadAsync(source);
            var package = uploaded.Release;
            var manifest = package.Manifest;

            if (await _releaseRepository.AnyAsync(x => x.Version == manifest.Version))
            {
                throw new BusinessException(DevicesErrorCodes.RolloutReleaseVersionExists)
                    .WithData("Version", manifest.Version);
            }

            var blobName = $"{manifest.Version}/{package.PackageSha256}.zip";
            await _blobContainer.SaveAsync(blobName, package.Content, overrideExisting: true);

            var release = await _rolloutManager.RegisterReleaseAsync(
                new BranchBoxReleaseRegistration(
                    manifest.Version,
                    manifest.PackageId,
                    manifest.RuntimeIdentifier,
                    manifest.MinimumCurrentVersion,
                    manifest.MaximumCurrentVersion,
                    manifest.TargetSchemaVersion,
                    manifest.PayloadSha256.ToLowerInvariant(),
                    package.PackageSha256,
                    package.Content.LongLength,
                    manifest.SigningKeyId,
                    manifest.PublishedAtUtc.UtcDateTime,
                    manifest.MinimumSyncProtocolVersion,
                    Encoding.UTF8.GetString(package.ManifestBytes),
                    blobName),
                input.IsSecurityRequired,
                input.Notes);

            // Genel kurulum paketi yüklendiyse aynı sürüm kutu kurulumuna da açılır.
            if (uploaded.InstallerContent != null)
            {
                var installerBlobName = $"{manifest.Version}/installer-{uploaded.InstallerSha256}.zip";
                await _blobContainer.SaveAsync(installerBlobName, uploaded.InstallerContent, overrideExisting: true);
                release.AttachInstaller(installerBlobName);
                await _releaseRepository.UpdateAsync(release);
            }

            return ObjectMapper.Map<BranchBoxRelease, BranchBoxReleaseDto>(release);
        }

        [Authorize(Policy = DevicesPermissions.HostBranchBoxRollouts.ManageReleases)]
        public async Task<BranchBoxReleaseDto> WithdrawAsync(Guid id, BranchBoxRolloutReasonDto input)
        {
            await _rolloutManager.WithdrawReleaseAsync(id, input.Reason);
            return await GetAsync(id);
        }

        [Authorize(Policy = DevicesPermissions.HostBranchBoxRollouts.ManageReleases)]
        public async Task<BranchBoxReleaseDto> SetSecurityRequiredAsync(Guid id, SetBranchBoxReleaseSecurityDto input)
        {
            await _rolloutManager.SetReleaseSecurityRequiredAsync(id, input.IsSecurityRequired, input.Reason);
            return await GetAsync(id);
        }
    }

    /// <summary>
    /// Rollout planları ve kutu hedefleri (host). Kutu okumaları filo kapsamındadır;
    /// kiracı/şube filtresi burada kontrollü kapatılır (bkz. <see cref="HostBranchBoxAppService"/>).
    /// </summary>
    [Authorize(Policy = DevicesPermissions.HostBranchBoxRollouts.Default)]
    public class HostBranchBoxRolloutAppService : AppService, IHostBranchBoxRolloutAppService
    {
        private readonly BranchBoxRolloutManager _rolloutManager;
        private readonly IRepository<BranchBoxRolloutPlan, Guid> _planRepository;
        private readonly IRepository<BranchBoxDesiredState, Guid> _desiredStateRepository;
        private readonly IRepository<BranchBoxRolloutAuditLog, Guid> _auditRepository;
        private readonly IDataFilter _dataFilter;

        public HostBranchBoxRolloutAppService(
            BranchBoxRolloutManager rolloutManager,
            IRepository<BranchBoxRolloutPlan, Guid> planRepository,
            IRepository<BranchBoxDesiredState, Guid> desiredStateRepository,
            IRepository<BranchBoxRolloutAuditLog, Guid> auditRepository,
            IDataFilter dataFilter)
        {
            _rolloutManager = rolloutManager;
            _planRepository = planRepository;
            _desiredStateRepository = desiredStateRepository;
            _auditRepository = auditRepository;
            _dataFilter = dataFilter;
        }

        public async Task<List<BranchBoxRolloutPlanDto>> GetListAsync()
        {
            var plans = await _planRepository.GetListAsync();
            var dtos = new List<BranchBoxRolloutPlanDto>();

            foreach (var plan in plans.OrderByDescending(x => x.CreationTime))
            {
                dtos.Add(await ToDtoAsync(plan, progress: null));
            }

            return dtos;
        }

        public async Task<BranchBoxRolloutPlanDto> GetAsync(Guid id)
        {
            return await ToDtoAsync(await _planRepository.GetAsync(id), progress: null);
        }

        [Authorize(Policy = DevicesPermissions.HostBranchBoxRollouts.ManagePlans)]
        public async Task<BranchBoxRolloutPlanDto> CreateAsync(CreateBranchBoxRolloutPlanDto input)
        {
            var plan = await _rolloutManager.CreatePlanAsync(
                input.Name, input.ReleaseId, input.ScopeTenantId, input.FailureThresholdPercent, input.ApplyDeadline);

            return await ToDtoAsync(plan, progress: null);
        }

        [Authorize(Policy = DevicesPermissions.HostBranchBoxRollouts.ManagePlans)]
        public async Task<BranchBoxRolloutPlanDto> StartAsync(Guid id)
        {
            var progress = await _rolloutManager.StartPlanAsync(id);
            return await ToDtoAsync(await _planRepository.GetAsync(id), progress);
        }

        [Authorize(Policy = DevicesPermissions.HostBranchBoxRollouts.ManagePlans)]
        public async Task<BranchBoxRolloutPlanDto> AdvanceAsync(Guid id)
        {
            var progress = await _rolloutManager.AdvancePlanAsync(id);
            return await ToDtoAsync(await _planRepository.GetAsync(id), progress);
        }

        [Authorize(Policy = DevicesPermissions.HostBranchBoxRollouts.ManagePlans)]
        public async Task<BranchBoxRolloutPlanDto> PauseAsync(Guid id, PauseBranchBoxRolloutDto input)
        {
            await _rolloutManager.PausePlanAsync(id, input.Reason);
            return await GetAsync(id);
        }

        [Authorize(Policy = DevicesPermissions.HostBranchBoxRollouts.ManagePlans)]
        public async Task<BranchBoxRolloutPlanDto> ResumeAsync(Guid id, BranchBoxRolloutReasonDto input)
        {
            var progress = await _rolloutManager.ResumePlanAsync(id, input.Reason);
            return await ToDtoAsync(await _planRepository.GetAsync(id), progress);
        }

        [Authorize(Policy = DevicesPermissions.HostBranchBoxRollouts.ManagePlans)]
        public async Task<BranchBoxRolloutPlanDto> CancelAsync(Guid id, BranchBoxRolloutReasonDto input)
        {
            await _rolloutManager.CancelPlanAsync(id, input.Reason);
            return await GetAsync(id);
        }

        public async Task<PagedResultDto<BranchBoxDesiredStateDto>> GetAssignmentsAsync(
            Guid id,
            GetBranchBoxRolloutAssignmentsDto input)
        {
            using (_dataFilter.Disable<IMultiTenant>())
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var query = (await _desiredStateRepository.GetQueryableAsync())
                    .Where(x => x.RolloutPlanId == id);
                var total = await AsyncExecuter.CountAsync(query);
                var items = await AsyncExecuter.ToListAsync(query
                    .OrderBy(x => x.ChangedAt)
                    .ThenBy(x => x.BranchBoxId)
                    .Skip(input.SkipCount)
                    .Take(Math.Min(input.MaxResultCount, 200)));

                return new PagedResultDto<BranchBoxDesiredStateDto>(
                    total,
                    items.Select(x => ObjectMapper.Map<BranchBoxDesiredState, BranchBoxDesiredStateDto>(x)).ToList());
            }
        }

        public async Task<BranchBoxDesiredStateDto?> GetBoxDesiredStateAsync(Guid branchBoxId)
        {
            using (_dataFilter.Disable<IMultiTenant>())
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var state = await _desiredStateRepository.FirstOrDefaultAsync(x => x.BranchBoxId == branchBoxId);
                return state == null ? null : ObjectMapper.Map<BranchBoxDesiredState, BranchBoxDesiredStateDto>(state);
            }
        }

        [Authorize(Policy = DevicesPermissions.HostBranchBoxRollouts.AssignBoxes)]
        public async Task<BranchBoxDesiredStateDto> AssignToBoxAsync(Guid branchBoxId, AssignBranchBoxReleaseDto input)
        {
            var state = await _rolloutManager.AssignDirectAsync(
                branchBoxId, input.ReleaseId, input.ApplyDeadline, input.Reason);

            return ObjectMapper.Map<BranchBoxDesiredState, BranchBoxDesiredStateDto>(state);
        }

        [Authorize(Policy = DevicesPermissions.HostBranchBoxRollouts.AssignBoxes)]
        public Task ClearBoxAssignmentAsync(Guid branchBoxId, BranchBoxRolloutReasonDto input)
        {
            return _rolloutManager.ClearAssignmentAsync(branchBoxId, input.Reason);
        }

        [Authorize(Policy = DevicesPermissions.HostBranchBoxRollouts.AssignBoxes)]
        public Task SetBoxRingAsync(Guid branchBoxId, SetBranchBoxRingDto input)
        {
            return _rolloutManager.SetRingAsync(branchBoxId, input.Ring);
        }

        public async Task<PagedResultDto<BranchBoxRolloutAuditLogDto>> GetAuditLogsAsync(GetBranchBoxRolloutAuditLogsDto input)
        {
            var query = (await _auditRepository.GetQueryableAsync())
                .WhereIf(input.RolloutPlanId.HasValue, x => x.RolloutPlanId == input.RolloutPlanId)
                .WhereIf(input.ReleaseId.HasValue, x => x.ReleaseId == input.ReleaseId)
                .WhereIf(input.BranchBoxId.HasValue, x => x.BranchBoxId == input.BranchBoxId);

            var total = await AsyncExecuter.CountAsync(query);
            var items = await AsyncExecuter.ToListAsync(query
                .OrderByDescending(x => x.CreationTime)
                .Skip(input.SkipCount)
                .Take(Math.Min(input.MaxResultCount, 200)));

            return new PagedResultDto<BranchBoxRolloutAuditLogDto>(
                total,
                items.Select(x => ObjectMapper.Map<BranchBoxRolloutAuditLog, BranchBoxRolloutAuditLogDto>(x)).ToList());
        }

        public async Task<BranchBoxRolloutComplianceDto> GetComplianceAsync()
        {
            var compliance = await _rolloutManager.GetComplianceAsync();

            return new BranchBoxRolloutComplianceDto
            {
                MinimumSafeVersion = compliance.MinimumSafeVersion,
                Boxes = compliance.Boxes
                    .Select(x => ObjectMapper.Map<BranchBoxComplianceItem, BranchBoxComplianceItemDto>(x))
                    .ToList()
            };
        }

        private async Task<BranchBoxRolloutPlanDto> ToDtoAsync(BranchBoxRolloutPlan plan, BranchBoxRolloutProgress? progress)
        {
            var dto = ObjectMapper.Map<BranchBoxRolloutPlan, BranchBoxRolloutPlanDto>(plan);
            progress ??= await _rolloutManager.GetProgressAsync(plan.Id);
            dto.Progress = ObjectMapper.Map<BranchBoxRolloutProgress, BranchBoxRolloutProgressDto>(progress);

            return dto;
        }
    }
}
