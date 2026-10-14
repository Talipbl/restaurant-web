using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Logging;
using Restaurant.Inventory;
using Restaurant.Inventory.Entities;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Bootstrap.Payloads;
using Restaurant.Sync.Definition;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Sync.Runtime;

/// <summary>
/// Tanım kanalının transfer bölümünü kutuya uygular. Transferin iki yazarı var: taslak ve gönderim
/// kaynağın, teslim ve iptal hedefin. Kutu eksik transferi ekler; var olan transfere yalnız karşı
/// tarafın ileri durumunu yazar. Kaynak kutu bunu transferin kendi metotlarıyla yapar: bu metotlar
/// gönderim maliyetine ve kaynak partilerine dokunmaz, geçersiz durum geçişini reddeder. Hedef kutuda
/// taslak duran transferde hedefin bilgisi yoktur; kaynağın ileri hâli denetimsiz, bütünüyle yazılır.
/// </summary>
public class BranchTransferChannelApplier : ITransientDependency
{
    private static readonly BootstrapRowWriteOptions MatchByLineKey = new() { MatchOwnedBySyncKey = true };

    private readonly IServiceProvider _serviceProvider;
    private readonly IDataFilter _dataFilter;
    private readonly ILogger<BranchTransferChannelApplier> _logger;

    public BranchTransferChannelApplier(
        IServiceProvider serviceProvider,
        IDataFilter dataFilter,
        ILogger<BranchTransferChannelApplier> logger)
    {
        _serviceProvider = serviceProvider;
        _dataFilter = dataFilter;
        _logger = logger;
    }

    /// <summary>
    /// Bölümü uygular ve kaydeder. Kutunun kaynak olduğu ve bu turda gönderilmişten iptale geçen
    /// transferleri döner; kaynak stoğunu çağıran geri yükler.
    /// </summary>
    public async Task<BranchTransferChannelResult> ApplyAsync(
        byte[] content,
        BootstrapImportContext context,
        CancellationToken cancellationToken = default)
    {
        var section = JsonSerializer.Deserialize<BootstrapSectionContent>(content, BootstrapJson.Options)
            ?? throw new BusinessException(SyncErrorCodes.DefinitionHashMismatch);

        var processed = 0L;
        var skippedUnknownType = 0L;
        var cancelledAfterSend = new List<StockTransfer>();

        // Soft-delete filtresi kapalı: silinmiş transfer görünmezse eksik sanılıp yeniden eklenirdi.
        using (_dataFilter.Disable<ISoftDelete>())
        using (_dataFilter.Disable<IMultiOrganizationUnit>())
        {
            foreach (var (typeName, rows) in section.Entities)
            {
                var type = BootstrapDbContextResolver.ResolveType(typeName);

                // Kutunun tanımadığı (daha yeni buluttan gelen) tip atlanır ve sayılır.
                if (type == null)
                {
                    skippedUnknownType += rows.Count;
                    continue;
                }

                if (type != typeof(StockTransfer))
                {
                    throw new BusinessException(SyncErrorCodes.BootstrapSectionNotClassified)
                        .WithData("EntityType", typeName)
                        .WithData("Section", DefinitionSyncConsts.StockTransfersSection);
                }

                var dbContext = await BootstrapDbContextResolver.GetDbContextAsync(_serviceProvider, type);
                var entityType = dbContext.Model.FindEntityType(type)!;

                foreach (var row in rows)
                {
                    EnsureInScope(entityType, row, context);

                    var existing = (StockTransfer?)dbContext.Find(type, BootstrapRowSerializer.ReadKey(entityType, row));

                    if (existing == null)
                    {
                        // Satır kimliği her veritabanında yerel üretilir; kutu kendi transfer satırlarını da
                        // ürettiği için buluttaki kimlik kutuda başka bir satırla çakışırdı.
                        BootstrapRowSerializer.Insert(dbContext, entityType, row, MatchByLineKey);
                    }
                    else if (existing.SourceOrganizationUnitId == context.OrganizationUnitId)
                    {
                        if (ApplyDestinationSide(existing, entityType, row))
                        {
                            cancelledAfterSend.Add(existing);
                        }
                    }
                    else if (existing.Status == StockTransferStatus.Draft &&
                             Rank(Read<StockTransferStatus>(entityType, row, nameof(StockTransfer.Status))) > Rank(existing.Status))
                    {
                        // Hedef kutuya başlangıç paketiyle taslak inmiş transferde hedefin kendi bilgisi yoktur;
                        // kaynağın ileri hâli bütünüyle yazılır, yoksa transfer kutuda taslak kalırdı.
                        BootstrapRowSerializer.Update(dbContext, dbContext.Entry(existing), row, MatchByLineKey);
                    }

                    processed++;
                }

                await dbContext.SaveChangesAsync(cancellationToken);
            }
        }

        return new BranchTransferChannelResult(processed, skippedUnknownType, cancelledAfterSend);
    }

    /// <summary>
    /// Kaynak kutudaki transfere hedefin teslimini ya da iptalini yazar. Transfer bu yazımla gönderilmişten
    /// iptale geçtiyse <c>true</c> döner. Doğru akışta oluşamayan bir geçiş gelirse transfer atlanır: turun
    /// düşmesi menü ve reçete dâhil bütün tanım kanalını durdururdu.
    /// </summary>
    private bool ApplyDestinationSide(StockTransfer existing, IEntityType entityType, BootstrapRow row)
    {
        var incoming = Read<StockTransferStatus>(entityType, row, nameof(StockTransfer.Status));

        if (Rank(incoming) <= Rank(existing.Status))
        {
            return false;
        }

        var previous = existing.Status;

        try
        {
            switch (incoming)
            {
                case StockTransferStatus.Received:
                    var receivedBy = Read<Guid?>(entityType, row, nameof(StockTransfer.ReceivedByUserId));
                    if (receivedBy == null)
                    {
                        LogSkipped(existing, incoming, "teslim alan kullanıcı yok");
                        return false;
                    }

                    var receivedAt = Read<DateTime?>(entityType, row, nameof(StockTransfer.ReceivedAt));
                    if (receivedAt == null)
                    {
                        LogSkipped(existing, incoming, "teslim zamanı yok");
                        return false;
                    }

                    existing.Receive(receivedBy.Value, receivedAt.Value, ReadReceivedQuantities(existing, entityType, row));
                    return false;

                case StockTransferStatus.Cancelled:
                    var cancelledAt = Read<DateTime?>(entityType, row, nameof(StockTransfer.CancelledAt));
                    if (cancelledAt == null)
                    {
                        LogSkipped(existing, incoming, "iptal zamanı yok");
                        return false;
                    }

                    existing.Cancel(cancelledAt.Value);
                    return previous == StockTransferStatus.Sent;

                default:
                    LogSkipped(existing, incoming, "kaynak tarafının durumu kutuya inmez");
                    return false;
            }
        }
        catch (BusinessException exception)
        {
            LogSkipped(existing, incoming, exception.Code ?? exception.Message);
            return false;
        }
    }

    /// <summary>Gelen teslim miktarlarını kutudaki satır kimliklerine satır anahtarıyla eşler.</summary>
    private static Dictionary<int, decimal> ReadReceivedQuantities(
        StockTransfer existing, IEntityType entityType, BootstrapRow row)
    {
        var lineType = entityType.FindNavigation(nameof(StockTransfer.Lines))!.TargetEntityType;
        var incomingByKey = (row.Owned.TryGetValue(nameof(StockTransfer.Lines), out var lines) ? lines : new List<BootstrapRow>())
            .ToDictionary(
                x => Read<Guid>(lineType, x, nameof(StockTransferLine.LineKey)),
                x => Read<decimal?>(lineType, x, nameof(StockTransferLine.ReceivedQuantity)));

        var quantities = new Dictionary<int, decimal>();
        foreach (var line in existing.Lines)
        {
            if (incomingByKey.TryGetValue(line.LineKey, out var quantity) && quantity.HasValue)
            {
                quantities[line.Id] = quantity.Value;
            }
        }

        // Eşleşmeyen satır kalırsa Receive tüm satırları istediği için reddeder; transfer atlanır.
        return quantities;
    }

    /// <summary>
    /// Kiracı ve taraf sınırı. Transferin tek bir şube alanı yoktur; kutunun şubesi kaynak ya da hedef
    /// olmalıdır, aksi hâlde bölüm uygulanmaz.
    /// </summary>
    private static void EnsureInScope(
        IEntityType entityType, BootstrapRow row, BootstrapImportContext context)
    {
        var tenantMismatch = BootstrapRowScope.FindMismatch(entityType, row, context.TenantId, context.OrganizationUnitId);
        var source = Read<Guid>(entityType, row, nameof(StockTransfer.SourceOrganizationUnitId));
        var destination = Read<Guid>(entityType, row, nameof(StockTransfer.DestinationOrganizationUnitId));

        if (tenantMismatch == null && (source == context.OrganizationUnitId || destination == context.OrganizationUnitId))
        {
            return;
        }

        throw new BusinessException(SyncErrorCodes.BootstrapPackageScopeMismatch)
            .WithData("EntityType", nameof(StockTransfer))
            .WithData("ExpectedOrganizationUnitId", context.OrganizationUnitId);
    }

    private static int Rank(StockTransferStatus status) => status switch
    {
        StockTransferStatus.Draft => 0,
        StockTransferStatus.Sent => 1,
        _ => 2
    };

    private static T Read<T>(IEntityType entityType, BootstrapRow row, string propertyName) =>
        row.Values.TryGetValue(propertyName, out var value)
            ? (T)BootstrapRowSerializer.ReadValue(entityType.FindProperty(propertyName)!, value)!
            : default!;

    private void LogSkipped(StockTransfer transfer, StockTransferStatus incoming, string reason) =>
        _logger.LogWarning(
            "Transfer {TransferNumber} ({TransferId}) kutuda {LocalStatus}, gelen {IncomingStatus}; uygulanmadı: {Reason}",
            transfer.TransferNumber, transfer.Id, transfer.Status, incoming, reason);
}

/// <param name="Processed">İşlenen satır sayısı (dokunulmayan mevcut transfer dâhil).</param>
/// <param name="SkippedUnknownType">Kutunun tanımadığı kayıt türü olduğu için atlanan satır sayısı.</param>
/// <param name="CancelledAfterSend">Kutunun kaynak olduğu ve gönderilmişten iptale geçen transferler.</param>
public sealed record BranchTransferChannelResult(
    long Processed, long SkippedUnknownType, IReadOnlyList<StockTransfer> CancelledAfterSend);
