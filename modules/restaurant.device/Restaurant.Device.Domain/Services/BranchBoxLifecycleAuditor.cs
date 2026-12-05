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
    /// <see cref="BranchBoxLifecycleAuditLog"/>'un tek yazma yolu.
    ///
    /// <para>
    /// <b>Her kayıt kendi iş biriminde yazılır</b> (<c>requiresNew: true, isTransactional: false</c>).
    /// Reddedilen aktivasyon ya da iptal <c>BusinessException</c> ile biter ve çağıranın iş birimini
    /// geri alır; denetim satırı o iş birimine yazılsaydı izde yalnız BAŞARILI işlemler kalırdı
    /// (<c>docs/pitfalls.md</c> → "İş birimi, transaction ve arka plan işleri").
    /// </para>
    ///
    /// <para>
    /// <b>Testte dikkat:</b> ayrı iş biriminde yazılan satır, AYNI dış iş biriminde okunduğunda
    /// görünmeyebilir. Testi böl: yaz → iş birimini bitir → yeni iş biriminde oku.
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
        /// Eylemi yapan taraf.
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

        /// <param name="activation">
        /// Aktivasyon kaydında verilir. Kendiliğinden aktivasyonda taraf oturumdan çıkarılmaz:
        /// <c>Machine</c> yazılır ve kaydın kişisi geçişi başlatan host kullanıcısıdır.
        /// </param>
        public virtual Task RecordSuccessAsync(
            Guid? tenantId,
            Guid organizationUnitId,
            Guid branchBoxId,
            BranchBoxLifecycleOperation operation,
            string? reason,
            Guid? cutoverAuthorizationId = null,
            Guid? bootstrapPackageId = null,
            BranchBoxActivationContext? activation = null)
        {
            return WriteAsync(
                tenantId, organizationUnitId, branchBoxId, operation, true, null, reason,
                cutoverAuthorizationId, bootstrapPackageId, activation);
        }

        public virtual Task RecordRejectionAsync(
            Guid? tenantId,
            Guid organizationUnitId,
            Guid branchBoxId,
            BranchBoxLifecycleOperation operation,
            string failureCode,
            string? reason,
            Guid? cutoverAuthorizationId = null,
            Guid? bootstrapPackageId = null,
            BranchBoxActivationContext? activation = null)
        {
            return WriteAsync(
                tenantId, organizationUnitId, branchBoxId, operation, false, failureCode, reason,
                cutoverAuthorizationId, bootstrapPackageId, activation);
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
            Guid? bootstrapPackageId,
            BranchBoxActivationContext? activation)
        {
            var isAutomatic = activation?.IsAutomatic == true;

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
                        isAutomatic ? BranchBoxActorSide.Machine : ResolveActorSide(),
                        cutoverAuthorizationId,
                        bootstrapPackageId,
                        isAutomatic ? activation!.InitiatedByUserId : null),
                    autoSave: true);
            }

            await uow.CompleteAsync();
        }
    }
}
