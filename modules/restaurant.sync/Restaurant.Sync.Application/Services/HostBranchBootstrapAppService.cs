using Microsoft.AspNetCore.Authorization;
using Restaurant.Devices;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using Restaurant.Devices.Permissions;
using Restaurant.Devices.Services;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Services;
using System;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Sync.Application.Services
{
    /// <summary>
    /// bkz. REST-322 - geçişin <b>host</b> ucu: hazırlık durumu, paket üretimi, aktivasyon ve
    /// geçişi iptal.
    ///
    /// <para>
    /// Bütün uçlar host-only izinle korunur ve hepsi <b>geçerli bir kiracı onayı</b> ister
    /// (iptal hariç — iptal zaten onaydan çıkış yoludur). Onayın kendisi kiracıda verilir
    /// (<see cref="CutoverAuthorizationAppService"/>); burada yalnız <b>tüketilir</b>.
    /// </para>
    ///
    /// <para>
    /// Controller'ı <c>api/host/sync/bootstrap</c> önekinde ve kutunun HTTP beyaz listesine
    /// girmez (kabul kriteri 9).
    /// </para>
    /// </summary>
    public class HostBranchBootstrapAppService : AppService, IHostBranchBootstrapAppService
    {
        private readonly BranchBootstrapPackageBuilder _packageBuilder;
        private readonly BranchCutoverAbortService _cutoverAbortService;
        private readonly BootstrapCutoverPreconditionChecker _preconditionChecker;
        private readonly CutoverAuthorizationManager _authorizationManager;
        private readonly IRepository<BranchBootstrapPackage, Guid> _packageRepository;
        private readonly IRepository<BranchBox, Guid> _boxRepository;
        private readonly BranchBoxManager _boxManager;
        private readonly IDataFilter _dataFilter;
        private readonly ICurrentTenant _currentTenant;

        public HostBranchBootstrapAppService(
            BranchBootstrapPackageBuilder packageBuilder,
            BranchCutoverAbortService cutoverAbortService,
            BootstrapCutoverPreconditionChecker preconditionChecker,
            CutoverAuthorizationManager authorizationManager,
            IRepository<BranchBootstrapPackage, Guid> packageRepository,
            IRepository<BranchBox, Guid> boxRepository,
            BranchBoxManager boxManager,
            IDataFilter dataFilter,
            ICurrentTenant currentTenant)
        {
            _packageBuilder = packageBuilder;
            _cutoverAbortService = cutoverAbortService;
            _preconditionChecker = preconditionChecker;
            _authorizationManager = authorizationManager;
            _packageRepository = packageRepository;
            _boxRepository = boxRepository;
            _boxManager = boxManager;
            _dataFilter = dataFilter;
            _currentTenant = currentTenant;
        }

        /// <summary>Geçiş önkoşullarının durumu; yalnızca okur, kilit koymaz, onay istemez.</summary>
        [Authorize(Policy = DevicesPermissions.HostBranchBoxes.Prepare)]
        public async Task<BootstrapCutoverReadinessDto> GetCutoverReadinessAsync(Guid boxId)
        {
            var box = await FindAcrossTenantsAsync(boxId);

            using (_currentTenant.Change(box.TenantId))
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var result = await _preconditionChecker.CheckAsync(box.OrganizationUnitId);

                return new BootstrapCutoverReadinessDto
                {
                    OpenOrderCount = result.OpenOrderCount,
                    OpenCashSessionCount = result.OpenCashSessionCount,
                    IsBusinessDayOpen = result.IsBusinessDayOpen,
                    IsSatisfied = result.IsSatisfied
                };
            }
        }

        /// <summary>
        /// Paket üretimi. Şube yazmalarını KAPATIR, yani aktivasyonla aynı ağırlıkta bir
        /// operasyondur; geçerli kiracı onayı olmadan çalışmaz (kabul kriteri 4). Onayın
        /// varlığı ve pakete bağlanması <see cref="BranchBootstrapPackageBuilder"/> içinde,
        /// yani kilidi koyan yerin yanında.
        /// </summary>
        [Authorize(Policy = DevicesPermissions.HostBranchBoxes.Prepare)]
        public async Task<BranchBootstrapManifestDto> PrepareAsync(PrepareBootstrapPackageDto input)
        {
            var package = await _packageBuilder.BuildAsync(input.BoxId);

            return MapToManifest(package);
        }

        /// <summary>
        /// bkz. REST-322 - şubenin yazma otoritesini kutuya devreder ve <b>kiracı onayını
        /// tüketir</b>; ikisi AYNI iş biriminde.
        ///
        /// <para>
        /// Eşzamanlı iki aktivasyonda onay yalnız bir kez tüketilir: ikinci yazım onayın
        /// <c>ConcurrencyStamp</c>'ine çarpar (kabul kriteri 6). Ayrı iş birimlerinde yapılsaydı
        /// ya onay tüketilip aktivasyon geri alınır (kiracı yeniden onay vermek zorunda kalırdı)
        /// ya da kutu Active olup onay açık kalırdı.
        /// </para>
        /// </summary>
        [Authorize(Policy = DevicesPermissions.HostBranchBoxes.Activate)]
        public async Task ActivateAsync(ActivateBranchBoxDto input)
        {
            var box = await FindAcrossTenantsAsync(input.BoxId);

            using (_currentTenant.Change(box.TenantId))
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var package = await GetActivatablePackageAsync(box.Id);

                var authorization = await _authorizationManager.ConsumeAsync(
                    box.OrganizationUnitId, box.Id, package.Id);

                // İz, geçişin DAYANDIĞI onayı ve paketi de taşır: "bu geçişe kim, hangi izinle
                // karar verdi" sorusu tek satırdan cevaplanabilmeli.
                await _boxManager.ActivateAsync(box.Id, authorization.Id, package.Id);
            }
        }

        /// <summary>
        /// bkz. REST-321 - yarıda kalan geçişten çıkış, host tarafı. Kiracı tarafındaki eşi
        /// <c>IBranchBootstrapAppService.AbortCutoverAsync</c>; ikisinin de bulunması bilinçli
        /// (host teknik arızada, kiracı fikir değişikliğinde iptal eder).
        /// </summary>
        [Authorize(Policy = DevicesPermissions.HostBranchBoxes.AbortCutover)]
        public async Task AbortCutoverAsync(AbortCutoverDto input)
        {
            await _cutoverAbortService.AbortAsync(input.BoxId, input.Reason);
        }

        /// <summary>
        /// Aktivasyonun dayandığı paket: kutunun uyguladığı, hâlâ geçerli olan en yeni paket.
        /// Onay bu pakete bağlı olmalıdır — kutunun fiilen uyguladığı paket dışındaki bir onay,
        /// kiracının izin verdiği geçiş değildir.
        /// </summary>
        private async Task<BranchBootstrapPackage> GetActivatablePackageAsync(Guid boxId)
        {
            var packages = await _packageRepository.GetListAsync(x => x.BranchBoxId == boxId);

            return packages
                .Where(x => x.Status == BootstrapPackageStatus.Ready)
                .OrderByDescending(x => x.CreationTime)
                .FirstOrDefault()
                ?? throw new BusinessException(SyncErrorCodes.BootstrapPackageNotAvailable)
                    .WithData("BoxId", boxId);
        }

        private async Task<BranchBox> FindAcrossTenantsAsync(Guid boxId)
        {
            using (_dataFilter.Disable<IMultiTenant>())
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var box = await _boxRepository.GetAsync(boxId);

                if (box.Status == BranchBoxStatus.Revoked)
                {
                    throw new BusinessException(DevicesErrorCodes.BranchBoxRevoked)
                        .WithData("BoxId", boxId);
                }

                return box;
            }
        }

        private static BranchBootstrapManifestDto MapToManifest(BranchBootstrapPackage package)
        {
            return BootstrapManifestMapper.Map(package);
        }
    }
}
