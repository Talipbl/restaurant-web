using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using System;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Users;
using Volo.Abp.Uow;

namespace Restaurant.Devices.Services
{
    /// <summary>
    /// bkz. REST-321 - <see cref="BranchBoxLifecycleAuditLog"/>'un tek yazma yolu.
    ///
    /// <para>
    /// <b>Her kayıt kendi iş biriminde yazılır</b> (<c>requiresNew: true, isTransactional: false</c>).
    /// Bu, kolaylık değil zorunluluk: reddedilen bir aktivasyon/iptal denemesi tanımı gereği
    /// <c>BusinessException</c> ile biter, istisna çağıranın iş birimini geri alır ve çağıranın
    /// iş birimine yazılmış denetim satırı da onunla birlikte kaybolur. Sonuç, yalnız BAŞARILI
    /// işlemleri gösteren bir denetim izi olurdu — yani tam da işe yaramayan iz
    /// (bkz. CLAUDE.md → "İstisna atan yolda yazılan sayaç/denetim kaydı GERİ ALINIR").
    /// </para>
    ///
    /// <para>
    /// <b>Testte dikkat:</b> ayrı iş biriminde yazılan satır, AYNI dış iş biriminde okunduğunda
    /// görünmeyebilir — dış <c>DbContext</c>'in change tracker'ı güncellenmez. Testi gerçek
    /// kullanım gibi böl: yaz → iş birimini bitir → yeni iş biriminde oku.
    /// </para>
    /// </summary>
    public class BranchBoxLifecycleAuditor : DomainService, ITransientDependency
    {
        private readonly IRepository<BranchBoxLifecycleAuditLog, Guid> _repository;
        private readonly IUnitOfWorkManager _unitOfWorkManager;
        private readonly ICurrentTenant _currentTenant;
        private readonly ICurrentUser _currentUser;

        public BranchBoxLifecycleAuditor(
            IRepository<BranchBoxLifecycleAuditLog, Guid> repository,
            IUnitOfWorkManager unitOfWorkManager,
            ICurrentTenant currentTenant,
            ICurrentUser currentUser)
        {
            _repository = repository;
            _unitOfWorkManager = unitOfWorkManager;
            _currentTenant = currentTenant;
            _currentUser = currentUser;
        }

        /// <summary>
        /// bkz. REST-322 - eylemi yapan taraf.
        ///
        /// <para>
        /// Kaynak <see cref="ICurrentUser"/>'ın KENDİ kiracı talebidir, <see cref="ICurrentTenant"/>
        /// değil: host uçları işi yapmadan önce <c>CurrentTenant.Change(box.TenantId)</c> bloğuna
        /// girdiği için ambient kiracıya bakan bir kural host eylemlerini "kiracı" diye
        /// kaydederdi — üstelik yanlışlık tam da denetimin en çok sorulan sorusunda ("dükkânı
        /// kim kapattı") ortaya çıkardı.
        /// </para>
        /// </summary>
        protected virtual BranchBoxActorSide ResolveActorSide()
        {
            if (!_currentUser.IsAuthenticated)
            {
                return BranchBoxActorSide.Machine;
            }

            return _currentUser.TenantId.HasValue
                ? BranchBoxActorSide.Tenant
                : BranchBoxActorSide.Host;
        }

        public virtual Task RecordSuccessAsync(
            Guid? tenantId,
            Guid organizationUnitId,
            Guid branchBoxId,
            BranchBoxLifecycleOperation operation,
            string? reason,
            Guid? cutoverAuthorizationId = null,
            Guid? bootstrapPackageId = null)
        {
            return WriteAsync(
                tenantId, organizationUnitId, branchBoxId, operation, true, null, reason,
                cutoverAuthorizationId, bootstrapPackageId);
        }

        public virtual Task RecordRejectionAsync(
            Guid? tenantId,
            Guid organizationUnitId,
            Guid branchBoxId,
            BranchBoxLifecycleOperation operation,
            string failureCode,
            string? reason,
            Guid? cutoverAuthorizationId = null,
            Guid? bootstrapPackageId = null)
        {
            return WriteAsync(
                tenantId, organizationUnitId, branchBoxId, operation, false, failureCode, reason,
                cutoverAuthorizationId, bootstrapPackageId);
        }

        private async Task WriteAsync(
            Guid? tenantId,
            Guid organizationUnitId,
            Guid branchBoxId,
            BranchBoxLifecycleOperation operation,
            bool isSuccessful,
            string? failureCode,
            string? reason,
            Guid? cutoverAuthorizationId,
            Guid? bootstrapPackageId)
        {
            using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);
            using (_currentTenant.Change(tenantId))
            {
                await _repository.InsertAsync(
                    new BranchBoxLifecycleAuditLog(
                        GuidGenerator.Create(),
                        tenantId,
                        organizationUnitId,
                        branchBoxId,
                        operation,
                        isSuccessful,
                        failureCode,
                        reason,
                        ResolveActorSide(),
                        cutoverAuthorizationId,
                        bootstrapPackageId),
                    autoSave: true);
            }

            await uow.CompleteAsync();
        }
    }
}
