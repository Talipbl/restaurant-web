using Microsoft.AspNetCore.Authorization;
using Restaurant.Devices.Dtos;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using Restaurant.Devices.Permissions;
using Restaurant.Devices.Rollout;
using Restaurant.Shared.MultiTenancy;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Auditing;
using Volo.Abp.BlobStoring;
using Volo.Abp.Content;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Json;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Devices.Services
{
    /// <summary>
    /// Şube kutusunun <b>host</b> yüzeyi: envanter, provizyon, teşhis ve geçişin yürütülmesi.
    ///
    /// <para>
    /// <b>Neden ayrı bir servis:</b> host kullanıcısının <c>TenantId</c>'si null olduğu için
    /// kiracının kutu kaydını ABP'nin kiracı filtresi gizler; kiracı yüzeyinden host bu akışı yürütemez.
    /// </para>
    ///
    /// <para>
    /// <b>Filtre kapatma deseni:</b> kutu KAYDINI bulmak için kiracı filtresi kapatılır, iş
    /// <c>CurrentTenant.Change(box.TenantId)</c> bloğunda yapılır. Filtre kapalıyken iş yapmak,
    /// kiracıya ait ikincil okumaları (şube adı, BranchOperationState) yanlış kiracıdan getirirdi.
    /// </para>
    ///
    /// <para>
    /// Controller'ı kutunun HTTP beyaz listesine <b>girmez</b>: host yönetimi şube LAN'ına açılmaz.
    /// </para>
    /// </summary>
    public class HostBranchBoxAppService : AppService, IHostBranchBoxAppService
    {
        private readonly BranchBoxManager _boxManager;
        private readonly IRepository<BranchBox, Guid> _boxRepository;
        private readonly IRepository<BranchBoxLifecycleAuditLog, Guid> _lifecycleAuditRepository;
        private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
        private readonly BranchBoxDtoFactory _dtoFactory;
        private readonly TenantCloudAddressResolver _cloudAddressResolver;
        private readonly IDataFilter _dataFilter;
        private readonly ICurrentTenant _currentTenant;
        private readonly IRepository<BranchBoxRelease, Guid> _releaseRepository;
        private readonly IBlobContainer<BranchBoxReleaseContainer> _releaseBlobContainer;
        private readonly IJsonSerializer _jsonSerializer;

        public HostBranchBoxAppService(
            BranchBoxManager boxManager,
            IRepository<BranchBox, Guid> boxRepository,
            IRepository<BranchBoxLifecycleAuditLog, Guid> lifecycleAuditRepository,
            IRepository<OrganizationUnit, Guid> organizationUnitRepository,
            BranchBoxDtoFactory dtoFactory,
            TenantCloudAddressResolver cloudAddressResolver,
            IDataFilter dataFilter,
            ICurrentTenant currentTenant,
            IRepository<BranchBoxRelease, Guid> releaseRepository,
            IBlobContainer<BranchBoxReleaseContainer> releaseBlobContainer,
            IJsonSerializer jsonSerializer)
        {
            _releaseRepository = releaseRepository;
            _releaseBlobContainer = releaseBlobContainer;
            _jsonSerializer = jsonSerializer;
            _boxManager = boxManager;
            _boxRepository = boxRepository;
            _lifecycleAuditRepository = lifecycleAuditRepository;
            _organizationUnitRepository = organizationUnitRepository;
            _dtoFactory = dtoFactory;
            _cloudAddressResolver = cloudAddressResolver;
            _dataFilter = dataFilter;
            _currentTenant = currentTenant;
        }

        /// <summary>
        /// Bütün kiracıların kutuları. Kiracı filtresi burada <b>kontrollü</b>
        /// biçimde kapatılır; her kutunun DTO'su kendi kiracı bağlamında kurulur.
        /// </summary>
        [Authorize(Policy = DevicesPermissions.HostBranchBoxes.Default)]
        public async Task<List<BranchBoxDto>> GetListAsync()
        {
            using (_dataFilter.Disable<IMultiTenant>())
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var boxes = await _boxRepository.GetListAsync();

                var dtos = new List<BranchBoxDto>();
                foreach (var box in boxes.OrderBy(b => b.Name))
                {
                    using (_currentTenant.Change(box.TenantId))
                    {
                        dtos.Add(await _dtoFactory.CreateAsync(box));
                    }
                }

                return dtos;
            }
        }

        [Authorize(Policy = DevicesPermissions.HostBranchBoxes.Default)]
        public async Task<BranchBoxDto> GetAsync(Guid id)
        {
            var box = await FindAcrossTenantsAsync(id);

            using (_currentTenant.Change(box.TenantId))
            {
                return await _dtoFactory.CreateAsync(box);
            }
        }

        [Authorize(Policy = DevicesPermissions.HostBranchBoxes.Create)]
        public async Task<BranchBoxDto> CreateAsync(HostCreateBranchBoxDto input)
        {
            // Kayıt hangi KİRACININ şubesinde açılıyorsa o kiracının bağlamında açılır; aksi
            // hâlde satır TenantId'siz (host'a ait) doğar ve hiçbir kiracı onu göremez.
            using (_currentTenant.Change(input.TenantId))
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var box = await _boxManager.CreateAsync(input.OrganizationUnitId, input.Name);

                return await _dtoFactory.CreateAsync(box);
            }
        }

        /// <summary>
        /// Kiracının şubeleri, o kiracının bağlamında okunur. Kiracının kendi OU ucunu
        /// <c>__tenant</c> başlığıyla çağırmak host'ta çalışmaz: oturum açmış kullanıcının kiracısı
        /// (host = null) çözümleme zincirinde önce gelir ve başlığı ezer.
        /// </summary>
        [Authorize(Policy = DevicesPermissions.HostBranchBoxes.Create)]
        public async Task<List<BranchBoxOrganizationUnitLookupDto>> GetTenantOrganizationUnitsAsync(Guid tenantId)
        {
            using (_currentTenant.Change(tenantId))
            {
                var units = await _organizationUnitRepository.GetListAsync();

                return ObjectMapper.Map<List<OrganizationUnit>, List<BranchBoxOrganizationUnitLookupDto>>(
                    units.OrderBy(u => u.Code).ToList());
            }
        }

        [Authorize(Policy = DevicesPermissions.HostBranchBoxes.Update)]
        public async Task<BranchBoxDto> UpdateAsync(Guid id, UpdateBranchBoxDto input)
        {
            return await WithBoxAsync(id, async box =>
            {
                box.SetName(input.Name);
                await _boxRepository.UpdateAsync(box, autoSave: true);

                return await _dtoFactory.CreateAsync(box);
            });
        }

        [Authorize(Policy = DevicesPermissions.HostBranchBoxes.ManageCredentials)]
        [DisableAuditing]
        public async Task<BranchBoxSecretDto> IssueEnrollmentTokenAsync(Guid id)
        {
            return await WithBoxAsync(id, async box =>
            {
                var token = await _boxManager.IssueEnrollmentTokenAsync(box.Id);

                return new BranchBoxSecretDto
                {
                    BoxId = box.Id,
                    Secret = token,
                    ExpiresAt = Clock.Now.Add(BranchBoxManager.DefaultEnrollmentTokenLifetime)
                };
            });
        }

        /// <summary>
        /// Kurulum dosyası: kutunun kiracısı, şubesi, kimliği ve kiracının bulut adresi; kutu
        /// <c>Pending</c> ise yeni bir enrollment token'ı (öncekiler geçersiz olur). Token
        /// taşıdığı için izni token üretimiyle aynıdır ve denetim kaydına girmez.
        /// </summary>
        [Authorize(Policy = DevicesPermissions.HostBranchBoxes.ManageCredentials)]
        [DisableAuditing]
        public async Task<BranchBoxInstallFileDto> GetInstallFileAsync(Guid id)
        {
            return await WithBoxAsync(id, async box =>
            {
                EnsureNotRevoked(box);
                return await CreateInstallFileAsync(box);
            });
        }

        /// <summary>
        /// Kutu kurulum paketinde seçilebilen sürümler. Sürüm filonun ortak malıdır (kiracısız);
        /// liste kutudan bağımsızdır, izin yine kurulum dosyasınınkidir.
        /// </summary>
        [Authorize(Policy = DevicesPermissions.HostBranchBoxes.ManageCredentials)]
        [DisableAuditing]
        public async Task<List<BranchBoxInstallableReleaseDto>> GetInstallableReleasesAsync()
        {
            var releases = await _releaseRepository.GetListAsync(
                x => x.Status == BranchBoxReleaseStatus.Available && x.InstallerBlobName != null);

            return releases
                .OrderByDescending(x => x.PublishedAt)
                .Select(x => new BranchBoxInstallableReleaseDto
                {
                    Id = x.Id,
                    Version = x.Version,
                    PublishedAt = x.PublishedAt
                })
                .ToList();
        }

        /// <summary>
        /// Kutu kurulum paketi: genel kurulum paketinin girdileri olduğu gibi kopyalanır, köke
        /// kurulum dosyası eklenir. Sürüm token üretilmeden ÖNCE sınanır: uygun olmayan sürüm
        /// isteği <c>Pending</c> kutunun geçerli token'ını yakmamalı. Zip bellekte değil geçici
        /// dosyada kurulur (paket ~200 MB).
        /// </summary>
        [Authorize(Policy = DevicesPermissions.HostBranchBoxes.ManageCredentials)]
        [DisableAuditing]
        public async Task<IRemoteStreamContent> GetInstallPackageAsync(Guid id, GetBranchBoxInstallPackageDto input)
        {
            return await WithBoxAsync(id, async box =>
            {
                EnsureNotRevoked(box);

                var release = await _releaseRepository.FindAsync(input.ReleaseId);
                if (release == null || !release.IsInstallable)
                {
                    throw new BusinessException(DevicesErrorCodes.BranchBoxInstallPackageReleaseUnavailable)
                        .WithData("ReleaseId", input.ReleaseId);
                }

                await using var installer = await _releaseBlobContainer.GetAsync(release.InstallerBlobName!);
                var installFile = await CreateInstallFileAsync(box);

                var output = new FileStream(
                    Path.Combine(Path.GetTempPath(), "branchbox-install-package-" + Guid.NewGuid().ToString("N") + ".zip"),
                    FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920,
                    FileOptions.DeleteOnClose | FileOptions.Asynchronous);
                try
                {
                    await WriteInstallPackageAsync(installer, installFile, output);
                    output.Position = 0;
                }
                catch
                {
                    await output.DisposeAsync();
                    throw;
                }

                return (IRemoteStreamContent)new RemoteStreamContent(
                    output,
                    BranchBoxInstallPackageNaming.GetFileName(box.Name, release.Version),
                    "application/zip",
                    disposeStream: true);
            });
        }

        private async Task WriteInstallPackageAsync(Stream installer, BranchBoxInstallFileDto installFile, Stream output)
        {
            using var source = new ZipArchive(installer, ZipArchiveMode.Read, leaveOpen: true);
            using var target = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);

            foreach (var entry in source.Entries)
            {
                // İç zip zaten sıkıştırılmış; yeniden sıkıştırmak yalnız işlemci harcar.
                var level = entry.FullName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                    ? CompressionLevel.NoCompression
                    : CompressionLevel.Optimal;
                var copy = target.CreateEntry(entry.FullName, level);
                copy.LastWriteTime = entry.LastWriteTime;

                if (entry.Name.Length == 0)
                {
                    continue;
                }

                await using var from = entry.Open();
                await using var to = copy.Open();
                await from.CopyToAsync(to);
            }

            var json = _jsonSerializer.Serialize(installFile, camelCase: true, indented: true);
            var fileEntry = target.CreateEntry(BranchBoxInstallFileConsts.FileName, CompressionLevel.Optimal);
            await using (var writer = new StreamWriter(fileEntry.Open(), new UTF8Encoding(false)))
            {
                await writer.WriteAsync(json);
            }
        }

        private static void EnsureNotRevoked(BranchBox box)
        {
            if (box.Status == BranchBoxStatus.Revoked)
            {
                throw new BusinessException(DevicesErrorCodes.BranchBoxRevoked)
                    .WithData("BoxId", box.Id);
            }
        }

        /// <summary>
        /// Kurulum dosyası: kutunun kiracısı, şubesi, kimliği ve kiracının bulut adresi; kutu
        /// <c>Pending</c> ise yeni bir enrollment token'ı (öncekiler geçersiz olur).
        /// </summary>
        private async Task<BranchBoxInstallFileDto> CreateInstallFileAsync(BranchBox box)
        {
            var file = new BranchBoxInstallFileDto
            {
                TenantId = box.TenantId,
                OrganizationUnitId = box.OrganizationUnitId,
                BoxId = box.Id,
                BoxName = box.Name,
                CloudBaseUrl = await _cloudAddressResolver.GetBaseUrlAsync(box.TenantId),
                IssuedAt = Clock.Now
            };

            // Kimliği olan kutu mevcut kimliğiyle yeniden kurulur; token yalnız ilk kurulum içindir.
            if (box.Status == BranchBoxStatus.Pending)
            {
                file.EnrollmentToken = await _boxManager.IssueEnrollmentTokenAsync(box.Id);
                file.EnrollmentTokenExpiresAt = Clock.Now.Add(BranchBoxManager.DefaultEnrollmentTokenLifetime);
            }

            return file;
        }

        [Authorize(Policy = DevicesPermissions.HostBranchBoxes.ManageCredentials)]
        [DisableAuditing]
        public async Task<BranchBoxSecretDto> RotateCredentialAsync(Guid id)
        {
            return await WithBoxAsync(id, async box =>
            {
                var credential = await _boxManager.RotateCredentialAsync(box.Id);

                return new BranchBoxSecretDto { BoxId = box.Id, Secret = credential };
            });
        }

        [Authorize(Policy = DevicesPermissions.HostBranchBoxes.Revoke)]
        public async Task<BranchBoxDto> RevokeAsync(Guid id, RevokeBranchBoxDto input)
        {
            return await WithBoxAsync(id, async box =>
                await _dtoFactory.CreateAsync(await _boxManager.RevokeAsync(box.Id, input.Reason)));
        }


        /// <summary>
        /// Acil iptal: onaysız müdahale, ayrı izin, zorunlu gerekçe. Şubeyi
        /// kurtarma bekler hâle getirir ama <b>tek başına şubeyi durdurmaz</b>.
        /// </summary>
        [Authorize(Policy = DevicesPermissions.HostBranchBoxes.EmergencyRevoke)]
        public async Task<BranchBoxDto> EmergencyRevokeAsync(Guid id, RevokeBranchBoxDto input)
        {
            return await WithBoxAsync(id, async box =>
                await _dtoFactory.CreateAsync(await _boxManager.EmergencyRevokeAsync(box.Id, input.Reason)));
        }

        [Authorize(Policy = DevicesPermissions.HostBranchBoxes.CompleteRecovery)]
        public async Task<BranchBoxDto> CompleteRecoveryAsync(Guid id, RevokeBranchBoxDto input)
        {
            return await WithBoxAsync(id, async box =>
            {
                await _boxManager.CompleteRecoveryAsync(box.Id, input.Reason);

                return await _dtoFactory.CreateAsync(await _boxRepository.GetAsync(box.Id));
            });
        }

        /// <summary>
        /// Şubenin sahipliğini değiştiren operasyonların izi; reddedilen
        /// denemeler dâhil.
        /// </summary>
        [Authorize(Policy = DevicesPermissions.HostBranchBoxes.Default)]
        public async Task<List<BranchBoxLifecycleAuditLogDto>> GetLifecycleAuditLogsAsync(Guid id)
        {
            var box = await FindAcrossTenantsAsync(id);

            using (_currentTenant.Change(box.TenantId))
            {
                var logs = await _lifecycleAuditRepository.GetListAsync(x => x.BranchBoxId == id);

                return logs
                    .OrderByDescending(x => x.CreationTime)
                    .Select(ObjectMapper.Map<BranchBoxLifecycleAuditLog, BranchBoxLifecycleAuditLogDto>)
                    .ToList();
            }
        }

        /// <summary>
        /// Kutuyu kiracı filtresi kapalıyken bulur, sonra işi kutunun KENDİ kiracı bağlamında
        /// yapar. Deseni tek yerde tutuyoruz: her uçta elle yazılsaydı bir yerde
        /// <c>CurrentTenant.Change</c> unutulur ve ikincil okumalar sessizce yanlış kiracıdan
        /// gelirdi.
        /// </summary>
        private async Task<TResult> WithBoxAsync<TResult>(Guid boxId, Func<BranchBox, Task<TResult>> action)
        {
            var box = await FindAcrossTenantsAsync(boxId);

            using (_currentTenant.Change(box.TenantId))
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                return await action(box);
            }
        }

        private async Task<BranchBox> FindAcrossTenantsAsync(Guid boxId)
        {
            using (_dataFilter.Disable<IMultiTenant>())
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                return await _boxRepository.GetAsync(boxId);
            }
        }
    }
}
