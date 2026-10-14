using Microsoft.Extensions.Localization;
using Restaurant.Devices.ChannelHealth;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Localization;
using Restaurant.Inventory.Services;
using Restaurant.Recipes.BackgroundJobs;
using Restaurant.Shared.Authority;
using Restaurant.Shared.Organizations;
using Restaurant.Shared.Sync;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Bootstrap.Payloads;
using Restaurant.Sync.Definition;
using Restaurant.Sync.Dtos;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.BackgroundJobs;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Sync.Runtime;

/// <summary>
/// Tanım aynasını uygular. IngredientDefinition, Recipe ve tedarikçi ailelerine yazar; satınalma
/// siparişini yalnız kutuda yoksa ekler; transferi durum sırasıyla uygular. Stok kartına tek yazdığı
/// şey, kaynağı bu şube olan ve gönderildikten sonra iptal edilen transferin geri yüklemesidir.
/// </summary>
public class DefinitionSnapshotApplier : IDefinitionSnapshotApplier, ITransientDependency
{
    private readonly RowSectionImporter _importer;
    private readonly BranchTransferChannelApplier _transferApplier;
    private readonly InventoryManager _inventory;
    private readonly IWriteAuthorityContext _writeAuthority;
    private readonly IBackgroundJobManager _jobs;
    private readonly IStringLocalizer<InventoryResource> _localizer;
    private readonly IRepository<IngredientDefinition, Guid> _definitionRepository;
    private readonly IRepository<Restaurant.Recipes.Recipe, Guid> _recipeRepository;
    private readonly IDataFilter _dataFilter;
    private readonly DefinitionSyncOptions _options;
    private readonly DownstreamChannelStatus _channelStatus;

    public DefinitionSnapshotApplier(
        RowSectionImporter importer,
        BranchTransferChannelApplier transferApplier,
        InventoryManager inventory,
        IWriteAuthorityContext writeAuthority,
        IBackgroundJobManager jobs,
        IStringLocalizer<InventoryResource> localizer,
        IRepository<IngredientDefinition, Guid> definitionRepository,
        IRepository<Restaurant.Recipes.Recipe, Guid> recipeRepository,
        IDataFilter dataFilter,
        Microsoft.Extensions.Options.IOptions<DefinitionSyncOptions> options,
        DownstreamChannelStatus channelStatus)
    {
        _importer = importer;
        _transferApplier = transferApplier;
        _inventory = inventory;
        _writeAuthority = writeAuthority;
        _jobs = jobs;
        _localizer = localizer;
        _definitionRepository = definitionRepository;
        _recipeRepository = recipeRepository;
        _dataFilter = dataFilter;
        _options = options.Value;
        _channelStatus = channelStatus;
    }

    public async Task<int> ApplyAsync(
        DefinitionSnapshotContentDto snapshot,
        Guid branchBoxId,
        CancellationToken cancellationToken = default)
    {
        SectionsResult result;

        // Satınalma siparişi ve transfer kutudan buluta olay olarak da akar; buluttan inen kayıt geri gönderilmez.
        using (SyncCaptureSuppressionScope.Begin())
        {
            result = await ApplySectionsAsync(snapshot, branchBoxId, cancellationToken);
        }

        // Geri yükleme kutunun kendi stok hareketidir: yakalama kapsamı dışında yazılır ve buluta olay
        // olarak gider. Tanım işçisi HTTP ara katmanından geçmediği için şube adına yazma yetkisi burada açılır.
        if (result.CancelledAfterSend.Count > 0)
        {
            using (_writeAuthority.Change(WriteAuthority.Branch(_options.OrganizationUnitId)))
            {
                await RestoreSourceStockAsync(result.CancelledAfterSend);
            }
        }

        // Sayılar tur bütünüyle uygulandıktan sonra bildirilir: düşen bir tur yeniden denendiğinde aynı
        // kayıtlar ikinci kez sayılmasın.
        _channelStatus.AddSkippedRecords(BranchBoxChannel.Definitions, result.Skipped);
        _channelStatus.AddUnknownEnumRecords(BranchBoxChannel.Definitions, result.UnknownEnumRecords);

        return result.Applied;
    }

    private async Task RestoreSourceStockAsync(IReadOnlyList<StockTransfer> transfers)
    {
        var restoredDefinitionIds = new List<Guid>();

        foreach (var transfer in transfers)
        {
            // Mal kaynağa fiziksel olarak döndü: gün kapalıysa ya da sayım sürüyorsa da yazılır, yoksa
            // tanım turu her denemede düşerdi.
            restoredDefinitionIds.AddRange(await _inventory.RestoreCancelledTransferToSourceAsync(
                transfer, _localizer["Note:TransferCancelled", transfer.TransferNumber].Value, overrideBranchFreeze: true));
        }

        if (restoredDefinitionIds.Count > 0)
        {
            await _jobs.EnqueueAsync(new RecalculateRecipeCostsJobArgs
            {
                IngredientDefinitionIds = restoredDefinitionIds.Distinct().ToList()
            });
        }
    }

    private async Task<SectionsResult> ApplySectionsAsync(
        DefinitionSnapshotContentDto snapshot,
        Guid branchBoxId,
        CancellationToken cancellationToken)
    {
        var byName = snapshot.Sections.ToDictionary(x => x.Name, StringComparer.Ordinal);
        var ingredients = GetRequired(byName, DefinitionSyncConsts.IngredientsSection);
        var recipes = GetRequired(byName, DefinitionSyncConsts.RecipesSection);
        var context = new BootstrapImportContext(
            Guid.NewGuid(), Guid.NewGuid(), branchBoxId, _options.TenantId, _options.OrganizationUnitId);

        var applied = 0L;
        var skipped = 0L;
        var unknownEnumRecords = 0L;

        async Task ImportAsync(
            DefinitionSnapshotSectionDto section, RowImportMode mode = RowImportMode.Upsert)
        {
            var result = await ImportAndVerifyAsync(section, context, cancellationToken, mode);
            applied += result.Applied;
            skipped += result.SkippedUnknownType;
            unknownEnumRecords += result.UnknownEnumRecords;
        }

        await ImportAsync(ingredients);
        await ImportAsync(recipes);

        // Satınalma bölümleri bulut sürümü yeniyse gelir; eski bulutta yokluk hata değildir.
        // Tedarikçi silmesi satırla iner (IsDeleted), bu yüzden aşağıdaki silme adımına girmez.
        if (byName.TryGetValue(DefinitionSyncConsts.SuppliersSection, out var suppliers))
        {
            await ImportAsync(suppliers);
        }

        // Gönderilmiş siparişin yazarı şubedir: kutuda olan siparişe dokunulmaz, yalnız eksik
        // olan eklenir. Bulutta açık görünen ama kutuda kapanmış sipariş kutuda kapalı kalır.
        if (byName.TryGetValue(DefinitionSyncConsts.PurchaseOrdersSection, out var purchaseOrders))
        {
            await ImportAsync(purchaseOrders, RowImportMode.InsertOnly);
        }

        // Transfer bölümü bulut sürümü yeniyse gelir. Var olan transfere yalnız karşı tarafın ileri durumu
        // yazılır; hedef kutuda taslak duran transfer bütünüyle yazılır (bkz. BranchTransferChannelApplier).
        IReadOnlyList<StockTransfer> cancelledAfterSend = Array.Empty<StockTransfer>();
        if (byName.TryGetValue(DefinitionSyncConsts.StockTransfersSection, out var transfers))
        {
            var result = await _transferApplier.ApplyAsync(transfers.Content, context, cancellationToken);
            if (result.Processed + result.SkippedUnknownType != transfers.RecordCount)
            {
                throw new BusinessException(SyncErrorCodes.BootstrapRecordCountMismatch)
                    .WithData("Section", transfers.Name)
                    .WithData("Expected", transfers.RecordCount)
                    .WithData("Actual", result.Processed + result.SkippedUnknownType);
            }

            applied += result.Processed;
            skipped += result.SkippedUnknownType;
            cancelledAfterSend = result.CancelledAfterSend;
        }

        // Full mirror'da kapsamdan çıkan kök, yeni satışta görünmemelidir. Fiziksel silme yok:
        // geçmiş sipariş ve RecipeVersion zinciri okunabilir kalır.
        using (_dataFilter.Disable<ISoftDelete>())
        using (_dataFilter.Disable<IMultiOrganizationUnit>())
        {
            applied += await SoftDeleteMissingAsync(
                _definitionRepository,
                ReadRootIds(ingredients.Content, typeof(IngredientDefinition)),
                cancellationToken);
            applied += await SoftDeleteMissingAsync(
                _recipeRepository,
                ReadRootIds(recipes.Content, typeof(Restaurant.Recipes.Recipe)),
                cancellationToken);
        }

        return new SectionsResult(checked((int)applied), skipped, unknownEnumRecords, cancelledAfterSend);
    }

    private sealed record SectionsResult(
        int Applied, long Skipped, long UnknownEnumRecords, IReadOnlyList<StockTransfer> CancelledAfterSend);

    private async Task<RowImportResult> ImportAndVerifyAsync(
        DefinitionSnapshotSectionDto section,
        BootstrapImportContext context,
        CancellationToken cancellationToken,
        RowImportMode mode = RowImportMode.Upsert)
    {
        var result = await _importer.ImportTolerantAsync(section.Name, context, section.Content, cancellationToken, mode);

        // Kutunun tanımadığı türün satırları atlanır ama sayıya dâhildir; kutunun bildiği türde
        // uygulanamayan bir satır sayıyı düşürür ve tur hata verir.
        if (result.Applied + result.SkippedUnknownType != section.RecordCount)
        {
            throw new BusinessException(SyncErrorCodes.BootstrapRecordCountMismatch)
                .WithData("Section", section.Name)
                .WithData("Expected", section.RecordCount)
                .WithData("Actual", result.Applied + result.SkippedUnknownType);
        }

        return result;
    }

    private static DefinitionSnapshotSectionDto GetRequired(
        IReadOnlyDictionary<string, DefinitionSnapshotSectionDto> sections,
        string name)
    {
        if (!sections.TryGetValue(name, out var section))
        {
            throw new BusinessException(SyncErrorCodes.DefinitionSectionMissing)
                .WithData("Section", name);
        }

        return section;
    }

    private static HashSet<Guid> ReadRootIds(byte[] bytes, Type entityType)
    {
        var content = JsonSerializer.Deserialize<BootstrapSectionContent>(bytes, BootstrapJson.Options)
            ?? throw new BusinessException(SyncErrorCodes.DefinitionHashMismatch);

        if (!content.Entities.TryGetValue(entityType.FullName!, out var rows))
        {
            return new HashSet<Guid>();
        }

        return rows
            .Where(x => x.Values.TryGetValue("Id", out _))
            .Select(x => x.Values["Id"].GetGuid())
            .ToHashSet();
    }

    private static async Task<int> SoftDeleteMissingAsync<TEntity>(
        IRepository<TEntity, Guid> repository,
        HashSet<Guid> incomingIds,
        CancellationToken cancellationToken)
        where TEntity : class, Volo.Abp.Domain.Entities.IEntity<Guid>, ISoftDelete
    {
        var local = await repository.GetListAsync(
            includeDetails: true, cancellationToken: cancellationToken);
        var stale = local.Where(x => !x.IsDeleted && !incomingIds.Contains(x.Id)).ToList();

        foreach (var entity in stale)
        {
            await repository.DeleteAsync(entity, autoSave: true, cancellationToken);
        }

        return stale.Count;
    }
}
