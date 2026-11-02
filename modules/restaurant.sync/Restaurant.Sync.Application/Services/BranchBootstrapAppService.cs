using Microsoft.AspNetCore.Authorization;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using Restaurant.Devices.Permissions;
using Restaurant.Devices.Services;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Services;
using System;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Auditing;
using Volo.Abp.Authorization;
using Volo.Abp.BlobStoring;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;

namespace Restaurant.Sync.Application.Services
{
    /// <summary>
    /// Başlangıç paketinin bulut ucu. İş kuralları
    /// <see cref="BranchBootstrapPackageBuilder"/> ve <see cref="BootstrapCutoverPreconditionChecker"/>
    /// içinde; bu servis ince kalır.
    /// </summary>
    public class BranchBootstrapAppService : AppService, IBranchBootstrapAppService
    {
        private readonly BranchBootstrapPackageBuilder _packageBuilder;
        private readonly BranchCutoverAbortService _cutoverAbortService;
        private readonly BootstrapCutoverPreconditionChecker _preconditionChecker;
        private readonly IRepository<BranchBootstrapPackage, Guid> _packageRepository;
        private readonly IRepository<BranchBox, Guid> _boxRepository;
        private readonly BranchBoxManager _boxManager;
        private readonly IBlobContainer<BootstrapPackageContainer> _blobContainer;
        private readonly BootstrapSectionRegistry _registry;
        private readonly IDataFilter _dataFilter;
        private readonly ICurrentTenant _currentTenant;
        private readonly IOrganizationUnitScopeProvider _organizationUnitScopeProvider;
        private readonly BranchCutoverActivator _activator;

        public BranchBootstrapAppService(
            BranchBootstrapPackageBuilder packageBuilder,
            BranchCutoverAbortService cutoverAbortService,
            BootstrapCutoverPreconditionChecker preconditionChecker,
            IRepository<BranchBootstrapPackage, Guid> packageRepository,
            IRepository<BranchBox, Guid> boxRepository,
            BranchBoxManager boxManager,
            IBlobContainer<BootstrapPackageContainer> blobContainer,
            BootstrapSectionRegistry registry,
            IDataFilter dataFilter,
            ICurrentTenant currentTenant,
            IOrganizationUnitScopeProvider organizationUnitScopeProvider,
            BranchCutoverActivator activator)
        {
            _organizationUnitScopeProvider = organizationUnitScopeProvider;
            _activator = activator;
            _packageBuilder = packageBuilder;
            _cutoverAbortService = cutoverAbortService;
            _preconditionChecker = preconditionChecker;
            _packageRepository = packageRepository;
            _boxRepository = boxRepository;
            _boxManager = boxManager;
            _blobContainer = blobContainer;
            _registry = registry;
            _dataFilter = dataFilter;
            _currentTenant = currentTenant;
        }

        /* ========================================
         * YÖNETİCİ UÇLARI
         * ======================================== */

        /// <summary>
        /// Kiracının hazırlık kartı: geçişten önce neyin eksik olduğu. Yalnız okur. Kutu kiracı
        /// filtresiyle bulunur; şube kapsamı ayrıca sorulur, çünkü izin kiracı genelindedir ve
        /// kullanıcı erişemediği şubenin açık sipariş ve stok durumunu görmemelidir.
        /// </summary>
        [Authorize(Policy = DevicesPermissions.BranchBoxes.Default)]
        public async Task<BootstrapCutoverReadinessDto> GetCutoverReadinessAsync(Guid boxId)
        {
            var box = await GetBoxAsync(boxId);

            if (!await _organizationUnitScopeProvider.IsAccessibleAsync(box.OrganizationUnitId))
            {
                throw new AbpAuthorizationException();
            }

            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                return (await _preconditionChecker.EvaluateAsync(box)).ToDto();
            }
        }

        /// <summary>
        /// Yarıda kalan geçişten çıkış. <see cref="DevicesPermissions.BranchBoxes.AbortCutover"/>
        /// ile korunuyor ve bu izin bilinçli olarak <c>Activate</c>'ten AYRI: geçişi başlatamayan
        /// bir kiracı bile kendi dükkânını yeniden açabilmelidir, aksi hâlde kilitli kalma süresi
        /// host'un müsaitliğine bağlanırdı.
        /// </summary>
        [Authorize(Policy = DevicesPermissions.BranchBoxes.AbortCutover)]
        public async Task AbortCutoverAsync(AbortCutoverDto input)
        {
            await _cutoverAbortService.AbortAsync(input.BoxId, input.Reason);
        }

        /* ========================================
         * KUTUNUN ÇAĞIRDIĞI UÇ NOKTALAR
         * ======================================== */

        /// <summary>
        /// Kutu manifesti indirir. Kimlik <b>Connectable</b> seviyesinde doğrulanır: kutu paketi
        /// indirdiği sırada tanım gereği henüz <c>Active</c> değildir.
        /// </summary>
        [AllowAnonymous]
        [DisableAuditing]
        public async Task<BranchBootstrapManifestDto> GetManifestAsync(BootstrapPackageRequestDto input)
        {
            var (box, package) = await ResolveDownloadAsync(input);

            using (_currentTenant.Change(box.TenantId))
            {
                // Kutu paketi istediği anda aktarım başlamıştır: Enrolled/Failed → Syncing. Zaten
                // Syncing ise (kesintiden sonra devam) ya da bayrak kapalıyken Active ise dokunulmaz.
                if (box.Status is BranchBoxStatus.Enrolled or BranchBoxStatus.Failed)
                {
                    using (_dataFilter.Disable<IMultiOrganizationUnit>())
                    {
                        await _boxManager.BeginBootstrapAsync(box.Id);
                    }
                }

                return MapToManifest(package);
            }
        }

        [AllowAnonymous]
        [DisableAuditing]
        public async Task<BootstrapChunkDto> GetChunkAsync(BootstrapChunkRequestDto input)
        {
            var (box, package) = await ResolveDownloadAsync(input);

            // İstenen paket kutunun indirebileceği paket DEĞİLSE reddedilir: eski bir paketin
            // chunk'ı yeni pakete karışamaz.
            if (package.Id != input.PackageId)
            {
                throw new BusinessException(SyncErrorCodes.BootstrapPackageNotAvailable)
                    .WithData("RequestedPackageId", input.PackageId);
            }

            var section = package.Sections.FirstOrDefault(x => x.Name == input.SectionName);

            if (section == null || input.ChunkIndex < 0 || input.ChunkIndex >= section.ChunkCount)
            {
                throw new BusinessException(SyncErrorCodes.BootstrapPackageNotAvailable)
                    .WithData("PackageId", package.Id)
                    .WithData("SectionName", input.SectionName)
                    .WithData("ChunkIndex", input.ChunkIndex);
            }

            using (_currentTenant.Change(box.TenantId))
            {
                var content = await _blobContainer.GetAllBytesAsync(
                    BranchBootstrapPackageBuilder.BlobNameFor(
                        package.Id, section.Name, input.ChunkIndex));

                return new BootstrapChunkDto
                {
                    PackageId = package.Id,
                    SectionName = section.Name,
                    ChunkIndex = input.ChunkIndex,
                    ChunkCount = section.ChunkCount,
                    Content = content
                };
            }
        }

        /// <summary>
        /// Ready kapısı. Kutunun raporu manifestle ve kapsam kayıt defteriyle
        /// karşılaştırılır; kutunun "hazırım" demesi tek başına hiçbir şey ifade etmez.
        ///
        /// <para>
        /// Sonuç istisna değil, karar olarak döner (katalog/kimlik kanallarıyla aynı sözleşme):
        /// kutu "bulut ulaşılamıyor" ile "bulut reddetti" durumlarını ayırt edebilmeli. Red kutuyu
        /// <c>Failed</c>'a düşürür — hata görünür olur ve yeniden deneme mümkündür.
        /// </para>
        /// </summary>
        [AllowAnonymous]
        [DisableAuditing]
        public async Task<BootstrapCompletionResultDto> CompleteAsync(BootstrapCompletionDto input)
        {
            var (box, package) = await ResolveDownloadAsync(input);

            if (package.Id != input.PackageId)
            {
                throw new BusinessException(SyncErrorCodes.BootstrapPackageNotAvailable)
                    .WithData("RequestedPackageId", input.PackageId);
            }

            using (_currentTenant.Change(box.TenantId))
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                // Tekrar gelen rapor (kutu ağ kesintisinde cevabı alamamış olabilir) idempotenttir.
                if (box.Status is BranchBoxStatus.Ready or BranchBoxStatus.Active)
                {
                    return new BootstrapCompletionResultDto { IsReady = true };
                }

                var result = Evaluate(package, input);

                if (result.FailureCode != null)
                {
                    // MarkBootstrapFailedAsync kendi iş biriminde yazar: red bir karardır ve
                    // çağıranın işlemi başka bir sebeple geri alınsa bile iz kalmalı.
                    if (box.Status == BranchBoxStatus.Syncing)
                    {
                        await _boxManager.MarkBootstrapFailedAsync(box.Id, result.FailureCode);
                    }

                    return result;
                }

                // Ready kararı KENDİ transaction'lı iş biriminde tamamlanır; kendiliğinden
                // aktivasyon ayrı bir transaction'da kutuyu yeniden okur. İsteğin iş birimi kutu
                // satırını yazmaz: aynı satırı güncelleyen iç içe iki transaction SQL Server'da
                // birbirini beklerdi. Aktivasyon düşerse kutu Ready kalır ve rapor yine kabul edilir.
                using (var readyUow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: true))
                {
                    await _boxManager.MarkBootstrapReadyAsync(box.Id);
                    await readyUow.CompleteAsync();
                }

                await _activator.TryActivateAutomaticallyAsync(box.Id);

                return new BootstrapCompletionResultDto { IsReady = true };
            }
        }

        /// <summary>
        /// Kapının kuralları, sırayla. İlk ihlal kararı belirler; eksik bölümler ayrıca listelenir
        /// ki yönetim ekranı "neden hazır değil" sorusunu tek turda cevaplayabilsin.
        /// </summary>
        private BootstrapCompletionResultDto Evaluate(BranchBootstrapPackage package, BootstrapCompletionDto input)
        {
            var result = new BootstrapCompletionResultDto();

            var reported = input.Sections
                .GroupBy(x => x.Name, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.Last().AppliedRecordCount, StringComparer.Ordinal);

            result.MissingSections = _registry.Sections
                .Where(s => s.IsRequired)
                .Select(s => s.Name)
                .Where(name => package.Sections.All(x => x.Name != name))
                .ToList();

            // 1) Pakete girmeyen ama zorunlu olan tipler dış kanallarla gelir.
            if (!input.IsIdentityComplete)
            {
                result.FailureCode = SyncErrorCodes.BootstrapIdentityIncomplete;
                return result;
            }

            if (!input.IsCatalogComplete)
            {
                result.FailureCode = SyncErrorCodes.BootstrapCatalogIncomplete;
                return result;
            }

            // 2) Her zorunlu bölüm manifestteki sayıyla uygulanmış olmalı.
            foreach (var section in package.Sections.Where(x => x.IsRequired))
            {
                if (!reported.TryGetValue(section.Name, out var applied) || applied != section.RecordCount)
                {
                    result.FailureCode = SyncErrorCodes.BootstrapRecordCountMismatch;
                    return result;
                }
            }

            // 3) Registry'nin zorunlu saydığı her bölüm pakette olmalı. Tanımı olmayan bölüm de
            //    buraya düşer: yarım kutu Ready olamaz.
            if (result.MissingSections.Count > 0)
            {
                result.FailureCode = SyncErrorCodes.BootstrapRequiredSectionMissing;
            }

            return result;
        }

        /* ========================================
         * ORTAK
         * ======================================== */

        /// <summary>
        /// Kutuyu kimlik sırrıyla doğrular ve indirilebilir paketini bulur.
        ///
        /// <para>
        /// Kiracı ve şube <b>kutunun kaydından</b> okunur, istekten değil. Bu, çalınmış bir
        /// sırrın başka şubenin geçmişini indirmesini imkânsız kılar.
        /// </para>
        /// </summary>
        private async Task<(BranchBox Box, BranchBootstrapPackage Package)> ResolveDownloadAsync(
            BootstrapPackageRequestDto input)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var box = await _boxRepository.FindAsync(input.BoxId);

                if (box == null || box.Status == BranchBoxStatus.Revoked)
                {
                    throw new BusinessException(SyncErrorCodes.BootstrapPackageNotAvailable)
                        .WithData("BoxId", input.BoxId);
                }

                if (!await _boxManager.ValidateCredentialAsync(
                        input.BoxId, input.Credential, BranchBoxAccessLevel.Connectable))
                {
                    throw new BusinessException(SyncErrorCodes.BootstrapPackageNotAvailable)
                        .WithData("BoxId", input.BoxId);
                }

                var packages = await _packageRepository.GetListAsync(x => x.BranchBoxId == box.Id);

                var package = packages
                    .Where(x => x.IsDownloadable(Clock.Now))
                    .OrderByDescending(x => x.CreationTime)
                    .FirstOrDefault();

                if (package == null)
                {
                    throw new BusinessException(SyncErrorCodes.BootstrapPackageNotAvailable)
                        .WithData("BoxId", input.BoxId);
                }

                return (box, package);
            }
        }

        private async Task<BranchBox> GetBoxAsync(Guid boxId)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                return await _boxRepository.GetAsync(boxId);
            }
        }

        private static BranchBootstrapManifestDto MapToManifest(BranchBootstrapPackage package)
        {
            return BootstrapManifestMapper.Map(package);
        }
    }
}
