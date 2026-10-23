using Restaurant.Devices;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using Restaurant.Devices.Services;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Entities;
using System;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Sync.Bootstrap
{
    /// <summary>
    /// Hazırlanmış ama tamamlanmamış bir kutu geçişinden <b>tek işlemle</b> çıkış.
    ///
    /// <para>
    /// <b>Neden Sync'te:</b> cutover kilidini paket üretimi (<see cref="BranchBootstrapPackageBuilder"/>)
    /// koyar. Bu yol olmasaydı kilidi yalnız aktivasyon (<c>BranchBoxManager.ActivateAsync</c>)
    /// kaldırırdı; aktarım kalıcı olarak başarısız olursa ya da kiracı vazgeçerse şube satış
    /// yapamaz kalır, tek çıkış veritabanına elle müdahale olurdu.
    /// </para>
    ///
    /// <para>
    /// İptal <b>host'a da kiracıya da</b> açıktır (karar, bkz. ADR.md): host teknik arızada, kiracı
    /// fikir değişikliğinde iptal eder — dükkânın kilitli kalma süresi ancak iki çıkış da varsa
    /// kısalır.
    /// </para>
    /// </summary>
    public class BranchCutoverAbortService : DomainService
    {
        private readonly IRepository<BranchBox, Guid> _boxRepository;
        private readonly IRepository<BranchBootstrapPackage, Guid> _packageRepository;
        private readonly BranchOperationStateManager _branchOperationStateManager;
        private readonly BranchBoxLifecycleAuditor _lifecycleAuditor;
        private readonly BranchBoxManager _boxManager;
        private readonly IDataFilter _dataFilter;
        private readonly ICurrentTenant _currentTenant;

        public BranchCutoverAbortService(
            IRepository<BranchBox, Guid> boxRepository,
            IRepository<BranchBootstrapPackage, Guid> packageRepository,
            BranchOperationStateManager branchOperationStateManager,
            BranchBoxLifecycleAuditor lifecycleAuditor,
            BranchBoxManager boxManager,
            IDataFilter dataFilter,
            ICurrentTenant currentTenant)
        {
            _boxRepository = boxRepository;
            _packageRepository = packageRepository;
            _branchOperationStateManager = branchOperationStateManager;
            _lifecycleAuditor = lifecycleAuditor;
            _boxManager = boxManager;
            _dataFilter = dataFilter;
            _currentTenant = currentTenant;
        }

        public virtual async Task<BranchBox> AbortAsync(Guid branchBoxId, string reason)
        {
            if (string.IsNullOrWhiteSpace(reason))
            {
                throw new BusinessException(DevicesErrorCodes.BranchBoxReasonRequired);
            }

            BranchBox box;
            using (_dataFilter.Disable<IMultiTenant>())
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                box = await _boxRepository.GetAsync(branchBoxId);
            }

            using (_currentTenant.Change(box.TenantId))
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var state = await _branchOperationStateManager.FindAsync(box.OrganizationUnitId);

                // Aktive edilmiş kutuda iptal edilecek bir geçiş YOKTUR; geri almak istenen şey
                // aktivasyonun kendisiyse yol acil iptaldir (ayrı izin, kurtarma prosedürü).
                if (state is not { IsCutoverLocked: true } || state.CutoverBranchBoxId != box.Id)
                {
                    throw await RejectAsync(box, reason, DevicesErrorCodes.BranchBoxNoCutoverInProgress);
                }

                await _branchOperationStateManager.ReleaseCutoverLockAsync(box.OrganizationUnitId, box.Id);

                // Paket iptal edilmiş sayılır: kutu bir sonraki turunda yeni manifest bekler ve
                // yarım kalmış bir paketi uygulamaya devam etmez.
                await ExpirePackagesAsync(box.Id);

                // Paketi geçersiz olan Syncing/Ready kutu öyle kalsaydı Geçişi başlat ne paket
                // hazırlayabilir (hazırlık kartı Syncing'i engel sayar) ne aktive edebilirdi
                // (aktive edilecek paket yok). Failed'dan Geçişi başlat yeni paket hazırlar.
                if (box.Status is BranchBoxStatus.Syncing or BranchBoxStatus.Ready)
                {
                    await _boxManager.MarkBootstrapFailedAsync(box.Id, DevicesErrorCodes.BranchBoxCutoverAborted);
                }

                await _lifecycleAuditor.RecordSuccessAsync(
                    box.TenantId,
                    box.OrganizationUnitId,
                    box.Id,
                    BranchBoxLifecycleOperation.AbortCutover,
                    reason);

                return box;
            }
        }

        /// <summary>
        /// Üretilmiş ve üretilmekte olan paketleri <c>Expired</c> yapar. <c>Preparing</c> de
        /// kapsanır: yarıda kalmış bir üretim, iptalden sonra kutuya sunulabilir kalmamalı.
        /// </summary>
        private async Task ExpirePackagesAsync(Guid branchBoxId)
        {
            var packages = await _packageRepository.GetListAsync(x => x.BranchBoxId == branchBoxId);

            foreach (var package in packages.Where(x =>
                         x.Status is BootstrapPackageStatus.Ready or BootstrapPackageStatus.Preparing))
            {
                package.MarkExpired();
                await _packageRepository.UpdateAsync(package, autoSave: true);
            }
        }

        private async Task<BusinessException> RejectAsync(BranchBox box, string reason, string failureCode)
        {
            await _lifecycleAuditor.RecordRejectionAsync(
                box.TenantId,
                box.OrganizationUnitId,
                box.Id,
                BranchBoxLifecycleOperation.AbortCutover,
                failureCode,
                reason);

            return new BusinessException(failureCode)
                .WithData("BoxId", box.Id)
                .WithData("OrganizationUnitId", box.OrganizationUnitId);
        }
    }
}
