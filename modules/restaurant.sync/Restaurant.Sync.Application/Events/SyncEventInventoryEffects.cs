using System;
using System.Threading.Tasks;
using Restaurant.Inventory;
using Microsoft.Extensions.Localization;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Localization;
using Restaurant.Inventory.Services;
using Restaurant.Recipes.BackgroundJobs;
using Restaurant.Shared.Organizations;
using Volo.Abp.BackgroundJobs;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Sync.Events;

/// <summary>
/// Kutudan gelen envanter belgesinin bulutta başka bir şubeye dokunan sonucu. Kutu yalnız kendi
/// şubesinin stoğunu yazar; gönderilmiş transferi hedef şube iptal edince kaynak şubenin stoğunu
/// kaynağın yazarı geri yükler. Kaynak şubenin kutusu yoksa yazar buluttur; kutusu varsa iptal
/// transferle birlikte o kutuya iner ve stoğu kutu yükler.
/// </summary>
public class SyncEventInventoryEffects : ITransientDependency
{
    private readonly InventoryManager _inventory;
    private readonly BranchOperationStateManager _branchStates;
    private readonly IBackgroundJobManager _jobs;
    private readonly IStringLocalizer<InventoryResource> _localizer;

    public SyncEventInventoryEffects(
        InventoryManager inventory,
        BranchOperationStateManager branchStates,
        IBackgroundJobManager jobs,
        IStringLocalizer<InventoryResource> localizer)
    {
        _inventory = inventory;
        _branchStates = branchStates;
        _jobs = jobs;
        _localizer = localizer;
    }

    /// <summary>
    /// Olay uygulandıktan sonra, aynı iş biriminde çağrılır. Geri yükleme yalnız transfer bu olayla
    /// gönderilmiş durumdan iptale geçtiğinde yapılır; aynı iptal ikinci kez gelirse önceki durum
    /// zaten iptaldir ve bir şey yapılmaz.
    /// </summary>
    public virtual async Task ApplyAsync(SyncProjectionOutcome outcome, Guid branchId)
    {
        if (outcome.Entity is not StockTransfer { Status: StockTransferStatus.Cancelled } transfer ||
            outcome.PreviousTransferStatus != StockTransferStatus.Sent ||
            transfer.DestinationOrganizationUnitId != branchId)
        {
            return;
        }

        var sourceState = await _branchStates.FindAsync(transfer.SourceOrganizationUnitId);
        if (sourceState?.IsAuthorityHeldByBox == true)
        {
            return;
        }

        // Mal kaynağa fiziksel olarak döndü: kaynakta gün kapalıysa ya da sayım sürüyorsa da yazılır,
        // yoksa hedef şubenin akışı her denemede reddedilirdi. Geçiş kilidi ve sahiplik yine sorulur.
        var restoredDefinitionIds = await _inventory.RestoreCancelledTransferToSourceAsync(
            transfer, _localizer["Note:TransferCancelled", transfer.TransferNumber].Value, overrideBranchFreeze: true);

        if (restoredDefinitionIds.Count > 0)
        {
            await _jobs.EnqueueAsync(new RecalculateRecipeCostsJobArgs
            {
                IngredientDefinitionIds = restoredDefinitionIds
            });
        }
    }
}
