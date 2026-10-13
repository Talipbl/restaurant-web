using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Restaurant.Order.Repositories;
using Restaurant.Order.Services;
using Restaurant.Shared.Authority;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.BranchCommands;
using Restaurant.Sync.Entities;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Timing;
using Restaurant.Inventory;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Services;
using OrderEntity = Restaurant.Order.Entities.Order;
using OrderStatus = Restaurant.Order.OrderStatus;

namespace Restaurant.Sync.Events;

/// <summary>Projektörün bir olay için vardığı sonuç.</summary>
public sealed class SyncProjectionOutcome
{
    public SyncEventReadOutcome Outcome { get; private init; }

    public string? ErrorCode { get; private init; }

    /// <summary>Bekletmede açılacak mutabakat işaretinin türü.</summary>
    public SyncExceptionKind? ExceptionKind { get; private init; }

    public string? Detail { get; private init; }

    /// <summary>Yansıtılan aggregate; yalnız uygulanınca dolu.</summary>
    public object? Entity { get; private init; }

    /// <summary>Aggregate bulutta bu olayla ilk kez oluştu mu.</summary>
    public bool IsInserted { get; private init; }

    /// <summary>Transferin bu olaydan önceki buluttaki durumu; transfer değilse ya da yeni eklendiyse <c>null</c>.</summary>
    public StockTransferStatus? PreviousTransferStatus { get; private init; }

    /// <summary>Transferin buluttaki durumunu geri götüreceği için uygulanmayan durum; yoksa <c>null</c>.</summary>
    public StockTransferStatus? IgnoredTransferStatus { get; private init; }

    public static SyncProjectionOutcome Applied(object entity, bool inserted = false,
        StockTransferStatus? previousTransferStatus = null, StockTransferStatus? ignoredTransferStatus = null) =>
        new()
        {
            Outcome = SyncEventReadOutcome.Applicable,
            Entity = entity,
            IsInserted = inserted,
            PreviousTransferStatus = previousTransferStatus,
            IgnoredTransferStatus = ignoredTransferStatus
        };

    public static SyncProjectionOutcome Hold(SyncExceptionKind kind, string errorCode, string? detail) =>
        new() { Outcome = SyncEventReadOutcome.Hold, ExceptionKind = kind, ErrorCode = errorCode, Detail = detail };

    public static SyncProjectionOutcome Transient(string errorCode, string? detail = null) =>
        new() { Outcome = SyncEventReadOutcome.TransientReject, ErrorCode = errorCode, Detail = detail };

    public static SyncProjectionOutcome Permanent(string errorCode, string? detail = null) =>
        new() { Outcome = SyncEventReadOutcome.PermanentReject, ErrorCode = errorCode, Detail = detail };
}

/// <summary>
/// Kutudan gelen aggregate durumunu bulut tablolarına EF modeli üzerinden yazar. İş kuralı, fiyat,
/// vergi, maliyet ya da yetki kontrolü çalıştırmaz: durum kutuda fiilen oluşmuştur.
///
/// <para>
/// Bulutun otoritesindeki alanlar korunur: sahiplik alanları yalnız aggregate bulutta ilk kez
/// eklenirken gövdeden alınır. Domain'deki yazma koruması projeksiyonda çalışmaz (yazım EF ile
/// doğrudan yapılır); sahiplik kuralı bu yüzden burada uygulanır.
/// </para>
/// </summary>
public class SyncEventProjector : ITransientDependency
{
    private static readonly HashSet<string> OwnershipFields = new(StringComparer.Ordinal)
    {
        nameof(IBranchOwnedAggregate.OwnerOrganizationUnitId),
        nameof(IBranchOwnedAggregate.OwnershipAcquiredAt),
        nameof(IBranchOwnedAggregate.OwnershipVersion)
    };

    /// <summary>
    /// Veritabanında yabancı anahtarı olmayan ama yukarı akan başka bir kayda bağlı alanlar. Kasa hareketi
    /// oturumunun toplamlarına girer; başka şubenin oturumunu gösteren hareket o şubenin kasa hesabını değiştirirdi.
    /// </summary>
    private static readonly IReadOnlyDictionary<Type, (string Property, Type Principal)[]> LogicalReferences =
        new Dictionary<Type, (string, Type)[]>
        {
            [typeof(CashMovement)] = [(nameof(CashMovement.CashSessionId), typeof(CashSession))]
        };

    private readonly IServiceProvider _serviceProvider;
    private readonly IClock _clock;

    public SyncEventProjector(IServiceProvider serviceProvider, IClock clock)
    {
        _serviceProvider = serviceProvider;
        _clock = clock;
    }

    /// <summary>
    /// Gövdeyi ilgili bağlama yazar; kaydetmez. Çağıran, kiracı bağlamını açmış, şube ile soft delete
    /// filtrelerini kapatmış (aggregate silinmiş ya da başka şubede olabilir) ve bir
    /// <see cref="Restaurant.Shared.Sync.SyncProjectionScope"/> açmış olmalıdır; yansıtılan nesne o
    /// bağlama eklenir.
    /// </summary>
    /// <param name="upstreamTypes">Yukarı akan aggregate tipleri; bağlı aggregate kontrolü bunlara yapılır.</param>
    public static SyncProjectionOutcome Project(
        DbContext dbContext,
        IEntityType entityType,
        BootstrapRow body,
        Guid branchId,
        IReadOnlySet<Type> upstreamTypes)
    {
        var unmatched = FindOwnedWithoutMatchKey(entityType).ToList();
        if (unmatched.Count > 0)
        {
            return SyncProjectionOutcome.Hold(
                SyncExceptionKind.MissingLineKey,
                SyncErrorCodes.EventLineKeyMissing,
                string.Join(", ", unmatched));
        }

        var dependency = CheckDependencies(dbContext, entityType, branchId, upstreamTypes,
            property => body.Values.TryGetValue(property.Name, out var element)
                ? BootstrapRowSerializer.ReadValue(property, element)
                : null);
        if (dependency != null)
        {
            return dependency;
        }

        var existing = dbContext.Find(entityType.ClrType, BootstrapRowSerializer.ReadKey(entityType, body));

        if (existing == null && SyncEventTypes.NotCreatableOnBox.Contains(entityType.ClrType))
        {
            return SyncProjectionOutcome.Permanent(SyncErrorCodes.EventAggregateNotCreatable, entityType.ClrType.Name);
        }

        var transferRule = entityType.ClrType == typeof(StockTransfer)
            ? CheckTransfer(entityType, body, existing as StockTransfer, branchId)
            : null;
        if (transferRule != null)
        {
            return transferRule;
        }

        if (existing == null)
        {
            var inserted = BootstrapRowSerializer.Insert(dbContext, entityType, body,
                new BootstrapRowWriteOptions { MatchOwnedBySyncKey = true });
            Restaurant.Shared.Sync.SyncProjectionScope.Include(inserted);
            return ResolveLocalLineReferences(dbContext, inserted) ?? SyncProjectionOutcome.Applied(inserted, inserted: true);
        }

        // Transferin iki tarafı ayrı akışlarda gelir: kaynağın gecikmiş "gönderildi" durumu, hedefin
        // teslim ya da iptalinden sonra gelirse uygulanmaz. Olay kabul edilir ki kaynağın akışı durmasın.
        if (existing is StockTransfer stored && IsTransferRegression(stored.Status, ReadTransferStatus(entityType, body)))
        {
            return SyncProjectionOutcome.Applied(existing, previousTransferStatus: stored.Status,
                ignoredTransferStatus: ReadTransferStatus(entityType, body));
        }

        if (existing is IBranchOwnedAggregate owned && owned.OwnerOrganizationUnitId != branchId &&
            !IsReleasedOrderOfBranch(existing, branchId))
        {
            return SyncProjectionOutcome.Hold(
                SyncExceptionKind.Ownership,
                SyncErrorCodes.EventOwnershipMismatch,
                $"Sahip: {owned.OwnerOrganizationUnitId?.ToString() ?? "bulut"}");
        }

        // Gövde sınırı yalnız yeni durumu denetler; var olan kaydın şubesi ayrıca denetlenmezse kutu
        // başka şubenin kaydını kimliğiyle ezip kendi şubesine taşıyabilir.
        if (existing is IMultiOrganizationUnit scoped && scoped.OrganizationUnitId != branchId)
        {
            return SyncProjectionOutcome.Permanent(
                SyncErrorCodes.EventScopeMismatch, $"{entityType.ClrType.Name}.OrganizationUnitId");
        }

        // Gönderimden sonra siparişin yazarı şubedir; gönderilmemiş siparişe şubenin yazması bulutun kararını ezerdi.
        if (existing is PurchaseOrder { Status: not PurchaseOrderStatus.Sent } purchaseOrder)
        {
            return SyncProjectionOutcome.Permanent(SyncErrorCodes.EventAuthorityMismatch, $"PurchaseOrder.Status: {purchaseOrder.Status}");
        }

        var existingEntry = dbContext.Entry(existing);
        var existingDependency = CheckDependencies(dbContext, entityType, branchId, upstreamTypes,
            property => existingEntry.Property(property.Name).CurrentValue);
        if (existingDependency != null)
        {
            return existingDependency;
        }

        var previousTransferStatus = (existing as StockTransfer)?.Status;

        Restaurant.Shared.Sync.SyncProjectionScope.Include(existing);
        BootstrapRowSerializer.Update(dbContext, dbContext.Entry(existing), body, new BootstrapRowWriteOptions
        {
            MatchOwnedBySyncKey = true,
            PreservedOnUpdate = existing is IBranchOwnedAggregate ? OwnershipFields : new HashSet<string>()
        });

        return ResolveLocalLineReferences(dbContext, existing) ??
               SyncProjectionOutcome.Applied(existing, previousTransferStatus: previousTransferStatus);
    }

    /// <summary>
    /// Transferin tek bir şube alanı yoktur; gövdenin şube sınırı denetimi ona uygulanmaz. Olayı gönderen
    /// şube transferin kaynağı ya da hedefi olmalı, taraflar buluttaki kayıttakiyle aynı kalmalı ve şube
    /// yalnız kendi tarafının durumunu yazmalı: taslak ve gönderim kaynağın, teslim ve iptal hedefin.
    /// </summary>
    private static SyncProjectionOutcome? CheckTransfer(IEntityType entityType, BootstrapRow body, StockTransfer? existing, Guid branchId)
    {
        var source = (Guid)ReadBodyValue(entityType, body, nameof(StockTransfer.SourceOrganizationUnitId))!;
        var destination = (Guid)ReadBodyValue(entityType, body, nameof(StockTransfer.DestinationOrganizationUnitId))!;

        if ((source != branchId && destination != branchId) ||
            (existing != null && (existing.SourceOrganizationUnitId != source || existing.DestinationOrganizationUnitId != destination)))
        {
            return SyncProjectionOutcome.Permanent(SyncErrorCodes.EventScopeMismatch, "StockTransfer.OrganizationUnit");
        }

        var status = ReadTransferStatus(entityType, body);

        // Transferi kaynak oluşturur; hedef yalnız bulutta var olan transfere yazar. Aksi hâlde hedef kutu
        // başka bir şubeyi kaynak gösteren bir belgeyi bulutta yaratabilirdi.
        if (existing == null && status is not (StockTransferStatus.Draft or StockTransferStatus.Sent))
        {
            return SyncProjectionOutcome.Permanent(SyncErrorCodes.EventAggregateNotCreatable, $"StockTransfer.Status: {status}");
        }

        var writer = status is StockTransferStatus.Draft or StockTransferStatus.Sent ? source : destination;
        return writer == branchId
            ? null
            : SyncProjectionOutcome.Permanent(SyncErrorCodes.EventTransferSideMismatch, $"StockTransfer.Status: {status}");
    }

    private static bool IsTransferRegression(StockTransferStatus stored, StockTransferStatus incoming) =>
        stored != incoming && (stored is StockTransferStatus.Received or StockTransferStatus.Cancelled ||
                               (stored == StockTransferStatus.Sent && incoming == StockTransferStatus.Draft));

    private static StockTransferStatus ReadTransferStatus(IEntityType entityType, BootstrapRow body) =>
        (StockTransferStatus)ReadBodyValue(entityType, body, nameof(StockTransfer.Status))!;

    private static object? ReadBodyValue(IEntityType entityType, BootstrapRow body, string propertyName) =>
        BootstrapRowSerializer.ReadValue(entityType.FindProperty(propertyName)!, body.Values[propertyName]);

    /// <summary>
    /// Tedarikçi iadesinin satırı mal kabul satırını yerel kimlikle gösterir; kutudan gelen kimlik bulutta
    /// başka bir satırı gösterebilir. Bağ bulutta mal kabul satırının anahtarıyla bulunan satıra çevrilir.
    /// </summary>
    private static SyncProjectionOutcome? ResolveLocalLineReferences(DbContext dbContext, object entity)
    {
        if (entity is not SupplierReturn supplierReturn)
        {
            return null;
        }

        var receipt = (GoodsReceipt?)dbContext.Find(typeof(GoodsReceipt), supplierReturn.GoodsReceiptId);
        foreach (var line in supplierReturn.Lines.Where(x => x.GoodsReceiptLineKey.HasValue))
        {
            var receiptLine = receipt?.Lines.FirstOrDefault(x => x.LineKey == line.GoodsReceiptLineKey);
            if (receiptLine == null)
            {
                return SyncProjectionOutcome.Transient(
                    SyncErrorCodes.EventDependencyMissing, $"GoodsReceiptLine/{line.GoodsReceiptLineKey}");
            }

            dbContext.Entry(line).Property(nameof(SupplierReturnLine.GoodsReceiptLineId)).CurrentValue = receiptLine.Id;
        }

        return null;
    }

    /// <summary>
    /// Yansıtılan aggregate kapanmışsa şube sahipliğini bırakır; bulutta ilk kez yazılan stok hareketinin
    /// miktarını malzeme bakiyesine ve partiye uygular; olay bir merkez komutundan geldiyse komutu
    /// tamamlandı olarak işaretler. Projeksiyonla aynı iş biriminde, kayıttan önce çalışır.
    /// </summary>
    public virtual async Task ApplySideEffectsAsync(
        object entity,
        bool inserted,
        Guid branchId,
        Guid boxId,
        Guid eventId,
        Guid? actorUserId,
        Guid? causationId)
    {
        switch (entity)
        {
            // Bakiye yalnız hareket ilk kez yazılırken değişir: aynı hareketin sonraki olayı bakiyeyi
            // ikinci kez değiştirmez.
            case StockTransaction transaction when inserted:
                var costChangedDefinitionId = await Service<InventoryManager>().ApplyBranchStockTransactionAsync(transaction);
                if (costChangedDefinitionId.HasValue)
                {
                    // Reçete ve ürün maliyeti bulutun kendi türetmesidir; malzeme maliyeti değişince yeniden hesaplanır.
                    await Service<Volo.Abp.BackgroundJobs.IBackgroundJobManager>().EnqueueAsync(
                        new Restaurant.Recipes.BackgroundJobs.RecalculateRecipeCostsJobArgs
                        {
                            IngredientDefinitionIds = new List<Guid> { costChangedDefinitionId.Value }
                        });
                }

                break;
            case OrderEntity order when order.Status is OrderStatus.Closed or OrderStatus.Cancelled &&
                                        order.OwnerOrganizationUnitId == branchId:
                await Service<OrderOwnershipManager>().ReleaseAfterSuccessfulSyncAsync(
                    order, branchId, order.OwnershipVersion, actorUserId, eventId.ToString());
                await Service<IOrderRepository>().UpdateAsync(order, autoSave: false);
                break;
            case CashSession session when session.Status == CashSessionStatus.Closed &&
                                          session.OwnerOrganizationUnitId == branchId:
                await Service<CashSessionManager>().ReleaseOwnershipAfterSuccessfulSyncAsync(
                    session, branchId, session.OwnershipVersion, _clock.Now);
                break;
            case BusinessDay day when day.Status == BusinessDayStatus.Closed &&
                                      day.OwnerOrganizationUnitId == branchId:
                await Service<BusinessDayManager>().ReleaseOwnershipAfterSuccessfulSyncAsync(
                    day, branchId, day.OwnershipVersion, _clock.Now);
                break;
        }

        if (causationId.HasValue)
        {
            var branchCommands = Service<IRepository<BranchCommand, Guid>>();
            var branchCommand = await branchCommands.GetAsync(causationId.Value);
            if (branchCommand.BoxId != boxId || branchCommand.OrganizationUnitId != branchId)
            {
                throw new BusinessException(SyncErrorCodes.BranchCommandScopeMismatch);
            }

            if (branchCommand.Status != BranchCommandStatus.Completed)
            {
                branchCommand.ApplyOutcome(BranchCommandOutcome.Completed, _clock.Now,
                    errorCode: null, errorSummary: null, nextAttemptAt: null, replayCommandId: eventId);
                await branchCommands.UpdateAsync(branchCommand, autoSave: false);
            }
        }
    }

    /// <summary>
    /// Bulut, kapanan ya da iptal edilen siparişin sahipliğini kutunun olayını uyguladıktan sonra
    /// kendine alır. Siparişin kendi şubesinden sonra gelen olay kutunun aynı siparişe yazdığı durumdur;
    /// bekletilirse o şubenin arkasındaki bütün olaylar ve komutlar da bekler. Başka şubeye devredilmiş
    /// sipariş bu kurala girmez.
    /// </summary>
    private static bool IsReleasedOrderOfBranch(object existing, Guid branchId) =>
        existing is OrderEntity { Status: OrderStatus.Closed or OrderStatus.Cancelled, OwnerOrganizationUnitId: null } order &&
        order.OrganizationUnitId == branchId;

    /// <summary>
    /// Kimliği veritabanında üretilen ve eşleme anahtarı taşımayan owned satırlar. Bunların kutudaki
    /// kimliği bulutta başka şubenin satırıyla çakışabilir; satır güvenle eşlenemez.
    /// </summary>
    public static IEnumerable<string> FindOwnedWithoutMatchKey(IEntityType entityType)
    {
        foreach (var navigation in entityType.GetNavigations().Where(n => n.TargetEntityType.IsOwned()))
        {
            var target = navigation.TargetEntityType;
            var generatedKey = target.FindPrimaryKey()!.Properties.Any(p => p.ValueGenerated == ValueGenerated.OnAdd);

            if (navigation.IsCollection && generatedKey && BootstrapRowSerializer.FindSyncMatchKey(target) == null)
            {
                yield return $"{entityType.ClrType.Name}.{navigation.Name}";
            }

            foreach (var nested in FindOwnedWithoutMatchKey(target))
            {
                yield return nested;
            }
        }
    }

    /// <summary>
    /// Yukarı akan başka bir aggregate'e bağlı olay: bağlı kayıt bulutta yoksa olay bekler (akışlar
    /// birbirini beklemez); varsa ve başka şubenin kaydıysa olay kalıcı ret alır. Kendi gövdesinde
    /// şube alanı olmayan olayın (ör. ödeme) şube sınırı böylece bağlı kaydın şubesiyle denetlenir.
    /// Yabancı anahtar değerleri gövdeden ya da buluttaki var olan kayıttan okunur. Yabancı anahtarı
    /// olmayan bağlar (<see cref="LogicalReferences"/>) aynı kuralla denetlenir.
    /// </summary>
    private static SyncProjectionOutcome? CheckDependencies(
        DbContext dbContext,
        IEntityType entityType,
        Guid branchId,
        IReadOnlySet<Type> upstreamTypes,
        Func<IProperty, object?> valueOf)
    {
        foreach (var foreignKey in entityType.GetForeignKeys())
        {
            var principalType = foreignKey.PrincipalEntityType;
            if (foreignKey.IsOwnership || !upstreamTypes.Contains(principalType.ClrType))
            {
                continue;
            }

            var values = new object?[foreignKey.Properties.Count];
            for (var i = 0; i < values.Length; i++)
            {
                values[i] = valueOf(foreignKey.Properties[i]);
            }

            if (values.Any(x => x == null))
            {
                continue;
            }

            var outcome = CheckPrincipal(dbContext, principalType.ClrType, values, branchId);
            if (outcome != null)
            {
                return outcome;
            }
        }

        foreach (var (propertyName, principalType) in LogicalReferences.GetValueOrDefault(entityType.ClrType) ?? [])
        {
            var value = valueOf(entityType.FindProperty(propertyName)!);
            if (value == null)
            {
                continue;
            }

            var outcome = CheckPrincipal(dbContext, principalType, new[] { value }, branchId);
            if (outcome != null)
            {
                return outcome;
            }
        }

        return null;
    }

    /// <summary>
    /// Bağlı kayıt bulutta yoksa olay bekler; başka şubenin kaydıysa kalıcı ret alır.
    /// </summary>
    private static SyncProjectionOutcome? CheckPrincipal(DbContext dbContext, Type principalType, object?[] values, Guid branchId)
    {
        var principal = dbContext.Find(principalType, values);
        if (principal == null)
        {
            return SyncProjectionOutcome.Transient(
                SyncErrorCodes.EventDependencyMissing, $"{principalType.Name}/{string.Join(",", values)}");
        }

        if (principal is IMultiOrganizationUnit scoped && scoped.OrganizationUnitId != branchId)
        {
            return SyncProjectionOutcome.Permanent(
                SyncErrorCodes.EventScopeMismatch, $"{principalType.Name}.OrganizationUnitId");
        }

        return null;
    }

    private T Service<T>() where T : notnull =>
        Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<T>(_serviceProvider);
}
