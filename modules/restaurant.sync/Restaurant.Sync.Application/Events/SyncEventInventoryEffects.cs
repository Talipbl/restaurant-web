using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Restaurant.Inventory;
using Microsoft.Extensions.Localization;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Localization;
using Restaurant.Inventory.Services;
using Restaurant.Recipes.BackgroundJobs;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Entities;
using Volo.Abp.BackgroundJobs;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.Timing;

namespace Restaurant.Sync.Events;

/// <summary>
/// Kutudan gelen envanter belgesinin bulutta başka bir şubeye dokunan sonucu. Kutu yalnız kendi
/// şubesinin stoğunu yazar; gönderilmiş transferi hedef şube iptal edince kaynak şubenin stoğunu
/// kaynağın yazarı geri yükler. Kaynak şubenin kutusu yoksa yazar buluttur.
/// </summary>
public class SyncEventInventoryEffects : ITransientDependency
{
    private readonly InventoryManager _inventory;
    private readonly BranchOperationStateManager _branchStates;
    private readonly IBackgroundJobManager _jobs;
    private readonly IRepository<SyncException, Guid> _exceptions;
    private readonly IGuidGenerator _guids;
    private readonly IClock _clock;
    private readonly IStringLocalizer<InventoryResource> _localizer;

    public SyncEventInventoryEffects(
        InventoryManager inventory,
        BranchOperationStateManager branchStates,
        IBackgroundJobManager jobs,
        IRepository<SyncException, Guid> exceptions,
        IGuidGenerator guids,
        IClock clock,
        IStringLocalizer<InventoryResource> localizer)
    {
        _inventory = inventory;
        _branchStates = branchStates;
        _jobs = jobs;
        _exceptions = exceptions;
        _guids = guids;
        _clock = clock;
        _localizer = localizer;
    }

    /// <summary>
    /// Olay uygulandıktan sonra, aynı iş biriminde çağrılır. Geri yükleme yalnız transfer bu olayla
    /// gönderilmiş durumdan iptale geçtiğinde yapılır; aynı iptal ikinci kez gelirse önceki durum
    /// zaten iptaldir ve bir şey yapılmaz.
    /// </summary>
    public virtual async Task ApplyAsync(SyncProjectionOutcome outcome, SyncEventInbox inbox, Guid branchId)
    {
        // Kaynak, bulutta iptal edilmiş transferi göndermiş: gönderimin stok çıkışları uygulandı ama transfer
        // iptal kaldığı için mal geri dönmüş sayılmaz. Bulut stoğa dokunmaz, kaynak stoğunun geri yüklenmesi
        // mutabakata bırakılır.
        if (outcome.Entity is StockTransfer { Status: StockTransferStatus.Cancelled } ignored &&
            outcome.IgnoredTransferStatus == StockTransferStatus.Sent)
        {
            await FlagRestorePendingAsync(ignored, inbox, "Sent after Cancelled");
            return;
        }

        if (outcome.Entity is not StockTransfer { Status: StockTransferStatus.Cancelled } transfer ||
            outcome.PreviousTransferStatus != StockTransferStatus.Sent ||
            transfer.DestinationOrganizationUnitId != branchId)
        {
            return;
        }

        var sourceState = await _branchStates.FindAsync(transfer.SourceOrganizationUnitId);
        if (sourceState?.IsAuthorityHeldByBox == true)
        {
            await FlagRestorePendingAsync(transfer, inbox, $"SourceOrganizationUnitId: {transfer.SourceOrganizationUnitId}");
            return;
        }

        var restoredDefinitionIds = new List<Guid>();
        foreach (var line in transfer.Lines.Where(x => x.ReceivedQuantity is null))
        {
            var sourceCard = await _inventory.GetOrCreateIngredientAsync(line.IngredientDefinitionId, transfer.SourceOrganizationUnitId);

            // Mal kaynağa fiziksel olarak döndü: kaynakta gün kapalıysa ya da sayım sürüyorsa da yazılır,
            // yoksa hedef şubenin akışı her denemede reddedilirdi. Geçiş kilidi ve sahiplik yine sorulur.
            await _inventory.AddStockAsync(
                sourceCard.Id,
                line.SentQuantity,
                line.UnitCode,
                StockTransactionType.Transfer,
                unitCost: line.UnitCostAtSend,
                referenceNumber: transfer.TransferNumber,
                notes: _localizer["Note:TransferCancelled", transfer.TransferNumber].Value,
                overrideBranchFreeze: true);

            restoredDefinitionIds.Add(line.IngredientDefinitionId);
        }

        if (restoredDefinitionIds.Count > 0)
        {
            await _jobs.EnqueueAsync(new RecalculateRecipeCostsJobArgs
            {
                IngredientDefinitionIds = restoredDefinitionIds.Distinct().ToList()
            });
        }
    }

    private Task FlagRestorePendingAsync(StockTransfer transfer, SyncEventInbox inbox, string detail) =>
        _exceptions.InsertAsync(
            new SyncException(_guids.Create(), inbox, transfer.Id, SyncExceptionKind.TransferRestorePending,
                SyncErrorCodes.EventTransferRestorePending, detail, _clock.Now),
            autoSave: true);
}
