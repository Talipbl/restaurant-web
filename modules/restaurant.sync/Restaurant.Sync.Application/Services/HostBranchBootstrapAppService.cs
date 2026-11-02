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
    /// Geçişin <b>host</b> ucu: hazırlık durumu, Geçişi başlat (paket üretimi ya da aktivasyon)
    /// ve geçişi iptal.
    ///
    /// <para>
    /// Bütün uçlar host-only izinle korunur ve hepsi <b>geçerli bir kiracı onayı</b> ister
    /// (iptal hariç — iptal zaten onaydan çıkış yoludur). Onayın kendisi kiracıda verilir
    /// (<see cref="CutoverAuthorizationAppService"/>); burada yalnız <b>tüketilir</b>.
    /// </para>
    ///
    /// <para>
    /// Controller'ı <c>api/host/sync/bootstrap</c> önekinde ve kutunun HTTP beyaz listesine
    /// girmez.
    /// </para>
    /// </summary>
    public class HostBranchBootstrapAppService : AppService, IHostBranchBootstrapAppService
    {
        private readonly BranchBootstrapPackageBuilder _packageBuilder;
        private readonly BranchCutoverAbortService _cutoverAbortService;
        private readonly BootstrapCutoverPreconditionChecker _preconditionChecker;
        private readonly BranchCutoverActivator _activator;
        private readonly IRepository<BranchBox, Guid> _boxRepository;
        private readonly IDataFilter _dataFilter;
        private readonly ICurrentTenant _currentTenant;

        public HostBranchBootstrapAppService(
            BranchBootstrapPackageBuilder packageBuilder,
            BranchCutoverAbortService cutoverAbortService,
            BootstrapCutoverPreconditionChecker preconditionChecker,
            BranchCutoverActivator activator,
            IRepository<BranchBox, Guid> boxRepository,
            IDataFilter dataFilter,
            ICurrentTenant currentTenant)
        {
            _packageBuilder = packageBuilder;
            _cutoverAbortService = cutoverAbortService;
            _preconditionChecker = preconditionChecker;
            _activator = activator;
            _boxRepository = boxRepository;
            _dataFilter = dataFilter;
            _currentTenant = currentTenant;
        }

        /// <summary>Hazırlık kartı (engeller ve stok uyarısı); yalnızca okur, kilit koymaz, onay istemez.</summary>
        [Authorize(Policy = DevicesPermissions.HostBranchBoxes.Prepare)]
        public async Task<BootstrapCutoverReadinessDto> GetCutoverReadinessAsync(Guid boxId)
        {
            var box = await FindAcrossTenantsAsync(boxId);

            using (_currentTenant.Change(box.TenantId))
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                return (await _preconditionChecker.EvaluateAsync(box)).ToDto();
            }
        }

        /// <summary>
        /// Host'un tek geçiş eylemi. Önce hazırlık kartı değerlendirilir; engel varsa engelleri
        /// adıyla taşıyan hatayla durur (uyarı durdurmaz). Sonra kutunun durumuna göre:
        /// <c>Enrolled</c>/<c>Failed</c> → başlangıç paketi hazırlanır ve şube kilitlenir (geçerli
        /// kiracı onayı <see cref="BranchBootstrapPackageBuilder"/> içinde, kilidin yanında
        /// denetlenir); <c>Ready</c> → aktivasyon yeniden denenir ve onay tüketilir
        /// (<see cref="BranchCutoverActivator"/>; kutunun tamamlama raporu da aynı sınıfı kullanır,
        /// eşzamanlı iki denemede onay yalnız bir kez tüketilir).
        ///
        /// <para>
        /// İki izin birlikte istenir: başlatmak aktivasyonu da yürütüyor; yalnız paket hazırlama
        /// izni olan kullanıcı dolaylı olarak aktive edememeli. ABP metottaki bütün
        /// <c>[Authorize]</c> özniteliklerini birlikte uygular.
        /// </para>
        /// </summary>
        [Authorize(Policy = DevicesPermissions.HostBranchBoxes.Prepare)]
        [Authorize(Policy = DevicesPermissions.HostBranchBoxes.Activate)]
        public async Task<StartCutoverResultDto> StartCutoverAsync(StartCutoverDto input)
        {
            var box = await FindAcrossTenantsAsync(input.BoxId);

            using (_currentTenant.Change(box.TenantId))
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                await _preconditionChecker.EnsureSatisfiedAsync(box);
            }

            switch (box.Status)
            {
                case BranchBoxStatus.Enrolled:
                case BranchBoxStatus.Failed:
                    var package = await _packageBuilder.BuildAsync(box.Id);
                    return new StartCutoverResultDto
                    {
                        Step = StartCutoverStep.PackagePrepared,
                        PackageId = package.Id
                    };

                case BranchBoxStatus.Ready:
                    await _activator.ActivateAsync(box);
                    return new StartCutoverResultDto { Step = StartCutoverStep.Activated };

                default:
                    throw new BusinessException(SyncErrorCodes.BootstrapCutoverBoxNotEligible)
                        .WithData("BoxId", box.Id)
                        .WithData("Status", box.Status.ToString());
            }
        }

        /// <summary>
        /// Yarıda kalan geçişten çıkış, host tarafı. Kiracı tarafındaki eşi
        /// <c>IBranchBootstrapAppService.AbortCutoverAsync</c>; ikisinin de bulunması bilinçli
        /// (host teknik arızada, kiracı fikir değişikliğinde iptal eder).
        /// </summary>
        [Authorize(Policy = DevicesPermissions.HostBranchBoxes.AbortCutover)]
        public async Task AbortCutoverAsync(AbortCutoverDto input)
        {
            await _cutoverAbortService.AbortAsync(input.BoxId, input.Reason);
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
    }
}
