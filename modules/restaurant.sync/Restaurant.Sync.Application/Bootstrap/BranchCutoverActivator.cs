using Microsoft.Extensions.Logging;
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
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;

namespace Restaurant.Sync.Bootstrap;

/// <summary>
/// Aktivasyonun tek yeri: kutunun uyguladığı paketi bulur, o pakete bağlı kiracı onayını tüketir
/// ve şubenin yazma otoritesini kutuya devreder. İki çağıranı var: host'un geçiş eylemi (kutu
/// <c>Ready</c> iken) ve kutunun tamamlama raporu (aktarım tam bulununca kendiliğinden).
///
/// <para>
/// Onay tüketimi ile aktivasyon <b>aynı iş biriminde</b> yapılır: eşzamanlı iki aktivasyonda onay
/// yalnız bir kez tüketilir, ikinci yazım onayın <c>ConcurrencyStamp</c>'ine çarpar. Ayrı iş
/// birimlerinde yapılsaydı ya onay tüketilip aktivasyon geri alınır (kiracı yeniden onay vermek
/// zorunda kalırdı) ya da kutu <c>Active</c> olup onay açık kalırdı.
/// </para>
/// </summary>
public class BranchCutoverActivator : ITransientDependency
{
    private readonly IRepository<BranchBox, Guid> _boxRepository;
    private readonly IRepository<BranchBootstrapPackage, Guid> _packageRepository;
    private readonly CutoverAuthorizationManager _authorizationManager;
    private readonly BranchBoxManager _boxManager;
    private readonly BranchBoxLifecycleAuditor _lifecycleAuditor;
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly IDataFilter _dataFilter;
    private readonly ICurrentTenant _currentTenant;
    private readonly ILogger<BranchCutoverActivator> _logger;
    private readonly BranchOperationStateManager _branchOperationStateManager;

    public BranchCutoverActivator(
        IRepository<BranchBox, Guid> boxRepository,
        IRepository<BranchBootstrapPackage, Guid> packageRepository,
        CutoverAuthorizationManager authorizationManager,
        BranchBoxManager boxManager,
        BranchBoxLifecycleAuditor lifecycleAuditor,
        IUnitOfWorkManager unitOfWorkManager,
        IDataFilter dataFilter,
        ICurrentTenant currentTenant,
        ILogger<BranchCutoverActivator> logger,
        BranchOperationStateManager branchOperationStateManager)
    {
        _branchOperationStateManager = branchOperationStateManager;
        _boxRepository = boxRepository;
        _packageRepository = packageRepository;
        _authorizationManager = authorizationManager;
        _boxManager = boxManager;
        _lifecycleAuditor = lifecycleAuditor;
        _unitOfWorkManager = unitOfWorkManager;
        _dataFilter = dataFilter;
        _currentTenant = currentTenant;
        _logger = logger;
    }

    /// <summary>
    /// Host'un aktivasyonu: çağıranın iş biriminde çalışır, hata istisna olarak yukarı çıkar.
    /// </summary>
    public virtual Task<BranchBox> ActivateAsync(BranchBox box)
    {
        return ActivateCoreAsync(box, isAutomatic: false, new ActivationAttempt());
    }

    /// <summary>
    /// Kendiliğinden aktivasyon: kutunun aktarımı tam bulunup kutu <c>Ready</c> olduktan sonra
    /// çağrılır. Kendi transaction'lı iş biriminde kutuyu yeniden okur ve aktive etmeyi dener.
    ///
    /// <para>
    /// <b>İstisna yukarı çıkmaz.</b> Kutunun tamamlama raporu bu denemeden bağımsız olarak kabul
    /// edilmiştir; deneme düşerse kutu <c>Ready</c> kalır, sebep kutu kaydına kendi iş biriminde
    /// yazılır ve host Geçişi başlat ile yeniden dener. Onay aşamasında düşen deneme ayrıca
    /// denetim kaydına (taraf <c>Machine</c>) yazılır. Eşzamanlı bir aktivasyon kutuyu zaten
    /// <c>Active</c> yaptıysa hiçbir şey yazılmaz.
    /// </para>
    ///
    /// <para>
    /// Çağıranın iş birimi kutu satırını yazmamış olmalıdır: <c>Ready</c> kararı kendi iş biriminde
    /// tamamlanır, bu deneme ayrı bir transaction'dır. Aynı satırı güncelleyen iç içe iki
    /// transaction SQL Server'da birbirini bekler; test host'u transaction'ı kapattığı için testler
    /// bunu göstermez (<c>docs/pitfalls.md</c> "İş birimi, transaction ve arka plan işleri").
    /// </para>
    /// </summary>
    public virtual async Task TryActivateAutomaticallyAsync(Guid boxId)
    {
        BranchBox box;
        using (_dataFilter.Disable<IMultiTenant>())
        using (_dataFilter.Disable<IMultiOrganizationUnit>())
        {
            box = await _boxRepository.GetAsync(boxId);
        }

        using (_currentTenant.Change(box.TenantId))
        using (_dataFilter.Disable<IMultiOrganizationUnit>())
        {
            var attempt = new ActivationAttempt();
            string failureCode;

            try
            {
                using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: true);

                var current = await _boxRepository.GetAsync(boxId);
                if (current.Status != BranchBoxStatus.Ready)
                {
                    return;
                }

                await ActivateCoreAsync(current, isAutomatic: true, attempt);
                await uow.CompleteAsync();

                return;
            }
            catch (BusinessException exception)
            {
                failureCode = exception.Code ?? SyncErrorCodes.BootstrapAutomaticActivationFailed;
            }
            catch (AbpDbConcurrencyException)
            {
                failureCode = SyncErrorCodes.BootstrapAutomaticActivationFailed;
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    exception,
                    "Automatic activation of branch box {BoxId} failed unexpectedly; the box stays Ready.",
                    boxId);
                failureCode = SyncErrorCodes.BootstrapAutomaticActivationFailed;
            }

            await RecordAutomaticFailureAsync(box, failureCode, attempt);
        }
    }

    private async Task<BranchBox> ActivateCoreAsync(BranchBox box, bool isAutomatic, ActivationAttempt attempt)
    {
        using (_currentTenant.Change(box.TenantId))
        using (_dataFilter.Disable<IMultiOrganizationUnit>())
        {
            var package = await GetActivatablePackageAsync(box.Id);
            attempt.PackageId = package.Id;
            // Geçişi başlatan host kullanıcısı şube kilidindedir. Paketin CreatorId'si değil: host
            // kiracının paketini ürettiği için ABP o alanı boş bırakır (kiracılar farklı).
            attempt.Activation = isAutomatic
                ? BranchBoxActivationContext.Automatic(await FindCutoverInitiatorAsync(box))
                : BranchBoxActivationContext.Manual;

            BranchBoxCutoverAuthorization authorization;
            try
            {
                authorization = await _authorizationManager.ConsumeAsync(
                    box.OrganizationUnitId, box.Id, package.Id);
            }
            catch (BusinessException)
            {
                attempt.FailedAtApproval = true;
                throw;
            }

            // İz, geçişin DAYANDIĞI onayı ve paketi de taşır: "bu geçişe kim, hangi izinle
            // karar verdi" sorusu tek satırdan cevaplanabilmeli.
            return await _boxManager.ActivateAsync(box.Id, authorization.Id, package.Id, attempt.Activation);
        }
    }

    /// <summary>
    /// Sebep kutu kaydına yazılır (kutu hâlâ <c>Ready</c> ise); onay aşamasında düşen deneme
    /// denetim kaydına da girer. Yazım düşerse günlüğe yazılır, istisna yukarı çıkmaz.
    /// </summary>
    private async Task RecordAutomaticFailureAsync(BranchBox box, string failureCode, ActivationAttempt attempt)
    {
        try
        {
            var recorded = await _boxManager.RecordActivationFailureAsync(box.Id, failureCode);

            if (recorded && attempt.FailedAtApproval)
            {
                await _lifecycleAuditor.RecordRejectionAsync(
                    box.TenantId,
                    box.OrganizationUnitId,
                    box.Id,
                    BranchBoxLifecycleOperation.Activate,
                    failureCode,
                    reason: null,
                    cutoverAuthorizationId: null,
                    attempt.PackageId,
                    attempt.Activation);
            }
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Could not record the automatic activation failure {FailureCode} of branch box {BoxId}.",
                failureCode,
                box.Id);
        }
    }

    /// <summary>Şubeyi bu kutunun geçişi için kilitleyen kullanıcı; kilit yoksa ya da başka kutununsa null.</summary>
    private async Task<Guid?> FindCutoverInitiatorAsync(BranchBox box)
    {
        var state = await _branchOperationStateManager.FindAsync(box.OrganizationUnitId);

        return state?.CutoverBranchBoxId == box.Id ? state.CutoverLockedByUserId : null;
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

    /// <summary>Denemenin nerede düştüğü; hata kaydını ve denetim satırını belirler.</summary>
    private sealed class ActivationAttempt
    {
        public Guid? PackageId { get; set; }

        public BranchBoxActivationContext? Activation { get; set; }

        public bool FailedAtApproval { get; set; }
    }
}
