using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Bootstrap.Payloads;
using Restaurant.Sync.Runtime;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Sync.Bootstrap;

/// <summary>
/// Bölüm içeriğini kutuya uygulayan importer: başlangıç paketinin partileri ve tanım kanalının bölümleri
/// aynı doğrulama ve yazım döngüsünden geçer.
///
/// <para>
/// <b>Kapsam kayıt defteri İZİN LİSTESİDİR:</b> paketteki her tip sınıflandırılmış, <c>Excluded</c>
/// olmayan ve <b>bu bölüme ait</b> olmak zorundadır, değilse bölüm uygulanmaz. Yoksa bulut yanlışlıkla
/// <c>BranchBox</c> (kimlik hash'i) gönderse onu da yazardı.
/// </para>
///
/// <para>
/// <b>Kapsam ikinci kez doğrulanır:</b> satırda <c>TenantId</c> ya da <c>OrganizationUnitId</c>
/// sütunu varsa kutunun kapsamıyla eşleşmelidir. Arayüze değil sütuna bakılır ki
/// <c>OrderSequence</c> gibi şube taşıyan ama <c>IMultiOrganizationUnit</c> olmayan tipler de kapsansın.
/// </para>
/// </summary>
public class RowSectionImporter : ITransientDependency
{
    private readonly IServiceProvider _serviceProvider;
    private readonly BootstrapSectionRegistry _registry;
    private readonly IDataFilter _dataFilter;

    public RowSectionImporter(
        IServiceProvider serviceProvider,
        BootstrapSectionRegistry registry,
        IDataFilter dataFilter)
    {
        _serviceProvider = serviceProvider;
        _registry = registry;
        _dataFilter = dataFilter;
    }

    /// <summary>
    /// Bölümün bütün içeriğini tek seferde ve katı uygular: kutunun tanımadığı bir tip varsa bölüm reddedilir.
    /// Üretimde çağıranı yoktur, yalnız <c>BootstrapOrdersSection_Tests</c> kullanır; başlangıç paketi
    /// <see cref="ImportPartitionAsync"/> ile partili uygulanır.
    /// </summary>
    public async Task<long> ImportAsync(
        string sectionName,
        BootstrapImportContext context,
        byte[] content,
        CancellationToken cancellationToken = default,
        RowImportMode mode = RowImportMode.Upsert) =>
        (await ImportCoreAsync(sectionName, context, content, tolerant: false, cancellationToken, mode))
        .Applied;

    /// <summary>
    /// Sürekli tanım kanalı için toleranslı uygulama: kutunun CLR tipini hiç tanımadığı (daha yeni
    /// buluttan gelen) kayıt türü atlanır ve sayılır. Tanınan ama izin dışı bir tip yine reddedilir.
    /// </summary>
    public Task<RowImportResult> ImportTolerantAsync(
        string sectionName,
        BootstrapImportContext context,
        byte[] content,
        CancellationToken cancellationToken = default,
        RowImportMode mode = RowImportMode.Upsert) =>
        ImportCoreAsync(sectionName, context, content, tolerant: true, cancellationToken, mode);

    private async Task<RowImportResult> ImportCoreAsync(
        string sectionName,
        BootstrapImportContext context,
        byte[] content,
        bool tolerant,
        CancellationToken cancellationToken,
        RowImportMode mode)
    {
        var section = JsonSerializer.Deserialize<BootstrapSectionContent>(content, BootstrapJson.Options)
            ?? throw new BusinessException(SyncErrorCodes.BootstrapHashMismatch)
                .WithData("Section", sectionName);

        // Önce bütün tipler doğrulanıyor, SONRA yazılıyor: izin dışı bir tip ancak üçüncü
        // kümede fark edilseydi, ilk ikisi çoktan izlemeye alınmış olurdu.
        var targets = new List<(Type Type, List<BootstrapRow> Rows)>();
        var skipped = 0L;

        foreach (var (typeName, rows) in section.Entities)
        {
            if (tolerant && BootstrapDbContextResolver.ResolveType(typeName) == null)
            {
                skipped += rows.Count;
                continue;
            }

            targets.Add((ResolveAllowedType(sectionName, typeName), rows));
        }

        // Tipler paketteki sırayla DEĞİL, yabancı anahtar bağımlılığına göre
        // yazılır. Her tip kendi SaveChanges'inde yazıldığı için (IDENTITY_INSERT bir oturumda
        // tek tabloda açık kalabiliyor) EF'in kendi komut sıralaması devreye giremiyor: kapsam
        // tanımında Department listenin sonundaydı ve ona FK veren ProductVariant önce yazılıp
        // gerçek SQL Server'da FK ihlaliyle düşüyordu. Test host'unda görünmedi çünkü SQLite
        // yabancı anahtarları varsayılan olarak zorlamıyor.
        targets = await SortByDependencyAsync(targets);

        var (applied, unknownEnumRecords) = await WriteAsync(targets, context, tolerant, mode, cancellationToken);

        return new RowImportResult(applied, skipped, unknownEnumRecords);
    }

    /// <summary>
    /// Başlangıç paketinin bir partisini yazar: kök gruplar ve bağlı satırları. Dönen değer yazılan kayıt
    /// sayısıdır (kökler + bağlı satırlar; owned çocuklar sayılmaz).
    ///
    /// <para>
    /// <b>Önce bütün parti doğrulanır, sonra yazılır.</b> Her tipin izin listesinde ve bu bölümde olması,
    /// her satırın (owned çocuklarıyla) kiracı/şube kapsamı ve her bağlı satırın bağ alanının kökün
    /// anahtarına eşitliği yazımdan önce denetlenir. Satır satır denetim, aynı partide daha önce
    /// kaydedilmiş tipleri ancak transaction geri alınınca kaybettirirdi; ön doğrulama sonucu
    /// transaction'dan bağımsız kılar. Bağ denetimi ödeme gibi şube alanı olmayan kaydı, şube denetiminden
    /// geçmiş köküne bağlar: başka köke bağlı satır kapsam ihlalidir.
    /// </para>
    /// </summary>
    public async Task<long> ImportPartitionAsync(
        string sectionName,
        BootstrapImportContext context,
        IReadOnlyList<BootstrapRootGroup> groups,
        CancellationToken cancellationToken = default)
    {
        var rowsByType = new Dictionary<Type, List<BootstrapRow>>();
        var typeOrder = new List<Type>();

        void Add(Type type, BootstrapRow row)
        {
            if (!rowsByType.TryGetValue(type, out var rows))
            {
                rows = new List<BootstrapRow>();
                rowsByType[type] = rows;
                typeOrder.Add(type);
            }

            rows.Add(row);
        }

        foreach (var group in groups)
        {
            var rootType = ResolveAllowedType(sectionName, group.Type);
            var rootEntityType = await FindEntityTypeAsync(rootType);

            EnsureInScopeRecursive(rootEntityType, group.Row, context);
            Add(rootType, group.Row);

            foreach (var attached in group.Attached)
            {
                var attachedType = ResolveAllowedType(sectionName, attached.Type);
                var attachedEntityType = await FindEntityTypeAsync(attachedType);
                var (rootKey, linkProperty) = ResolveLink(rootEntityType, attachedEntityType, attached.LinkProperty, group.Row);

                foreach (var row in attached.Rows)
                {
                    EnsureInScopeRecursive(attachedEntityType, row, context);
                    EnsureLinkedToRoot(attachedEntityType, linkProperty, row, rootKey);
                    Add(attachedType, row);
                }
            }
        }

        var targets = await SortByDependencyAsync(typeOrder.Select(t => (t, rowsByType[t])).ToList());

        var (applied, _) = await WriteAsync(targets, context, tolerant: false, RowImportMode.Upsert, cancellationToken);

        return applied;
    }

    /// <summary>Doğrulanmış ve sıralanmış satırları yazar; başlangıç paketinin ve tanım kanalının ortak yazım döngüsü.</summary>
    private async Task<(long Applied, long UnknownEnumRecords)> WriteAsync(
        List<(Type Type, List<BootstrapRow> Rows)> targets,
        BootstrapImportContext context,
        bool tolerant,
        RowImportMode mode,
        CancellationToken cancellationToken)
    {
        var applied = 0L;
        var unknownEnumRecords = 0L;

        // Soft-delete filtresi kapalı: silinmiş bir satır mevcutken Find onu göremez, importer
        // "yok" sanıp ekler ve birincil anahtar çakışır. Şube filtresi kapalı: kapsamı bu sınıf
        // açıkça doğruluyor.
        using (_dataFilter.Disable<ISoftDelete>())
        using (_dataFilter.Disable<IMultiOrganizationUnit>())
        {
            foreach (var (type, rows) in targets)
            {
                var dbContext = await BootstrapDbContextResolver.GetDbContextAsync(_serviceProvider, type);
                var entityType = dbContext.Model.FindEntityType(type)!;

                foreach (var row in rows)
                {
                    EnsureInScopeRecursive(entityType, row, context);

                    var existing = dbContext.Find(type, BootstrapRowSerializer.ReadKey(entityType, row));

                    if (existing == null)
                    {
                        BootstrapRowSerializer.Insert(dbContext, entityType, row);
                    }
                    else if (mode == RowImportMode.Upsert)
                    {
                        BootstrapRowSerializer.Update(dbContext, dbContext.Entry(existing), row);
                    }

                    // Tanımsız enum değeri olduğu gibi yazılır; yalnız sayılır. Başlangıç paketinin büyük
                    // geçmişinde bu ek okuma yapılmaz.
                    if (tolerant && UnknownEnumCounter.RowHasUnknownEnum(entityType, row))
                    {
                        unknownEnumRecords++;
                    }

                    // Atlanan satır da sayılır: bölümün kayıt sayısı doğrulaması gelen satırı ölçer.
                    applied++;
                }

                // Identity anahtarlı tablo varsa (OrderLine) yazım IDENTITY_INSERT açıkken yapılır.
                await BootstrapIdentityInsert.SaveAsync(
                    dbContext, entityType, () => dbContext.SaveChangesAsync(cancellationToken), cancellationToken);
            }
        }

        return (applied, unknownEnumRecords);
    }

    /// <summary>
    /// Bölümdeki tipleri yabancı anahtar bağımlılığına göre sıralar: bir tipin FK verdiği tip ondan
    /// ÖNCE yazılır (kural ve gerekçe: <see cref="BootstrapTypeOrder"/>).
    /// </summary>
    public Task<List<(Type Type, List<BootstrapRow> Rows)>> SortByDependencyAsync(
        List<(Type Type, List<BootstrapRow> Rows)> targets) =>
        BootstrapTypeOrder.SortAsync(_serviceProvider, targets, x => x.Type);

    private Type ResolveAllowedType(string sectionName, string typeName)
    {
        var type = BootstrapDbContextResolver.ResolveType(typeName);

        if (type == null
            || !_registry.IsClassified(type)
            // Dışlanan tip de, başka kanalın taşıdığı tip de pakette KABUL EDİLMEZ:
            // aynı veriyi ikinci bir yoldan yazmak kanalların kapsam ve sıra kararlarını bozar.
            || _registry.Resolve(type) is not { Kind: not (BootstrapSectionKind.Excluded or BootstrapSectionKind.ExternalChannel) } registration
            || !string.Equals(registration.SectionName, sectionName, StringComparison.Ordinal))
        {
            throw new BusinessException(SyncErrorCodes.BootstrapSectionNotClassified)
                .WithData("EntityType", typeName)
                .WithData("Section", sectionName);
        }

        return type;
    }

    private async Task<IEntityType> FindEntityTypeAsync(Type type)
    {
        var dbContext = await BootstrapDbContextResolver.GetDbContextAsync(_serviceProvider, type);

        return dbContext.Model.FindEntityType(type)!;
    }

    /// <summary>
    /// Bağ alanını ve kökün anahtar değerini çözer. Alan bağlı tipte var olmalı ve kökün tek alanlı
    /// anahtarıyla aynı tipte olmalıdır. Bağlı tipin köke yabancı anahtarı varsa bağ o yabancı anahtar
    /// olmak zorundadır: başka bir alan seçilerek gerçek kök bağı denetimden kaçırılamaz. Yabancı anahtarı
    /// olmayan mantıksal bağda (kasa hareketi → kasa oturumu) bildirilen alan kullanılır.
    /// </summary>
    private static (object? RootKey, IProperty LinkProperty) ResolveLink(
        IEntityType rootEntityType,
        IEntityType attachedEntityType,
        string linkPropertyName,
        BootstrapRow rootRow)
    {
        var rootKeyProperties = rootEntityType.FindPrimaryKey()!.Properties;
        var linkProperty = string.IsNullOrEmpty(linkPropertyName) ? null : attachedEntityType.FindProperty(linkPropertyName);

        var foreignKeysToRoot = attachedEntityType.GetForeignKeys()
            .Where(fk => !fk.IsOwnership && fk.PrincipalEntityType.ClrType == rootEntityType.ClrType)
            .ToList();

        var isValidLink = rootKeyProperties.Count == 1
            && linkProperty != null
            && (Nullable.GetUnderlyingType(linkProperty.ClrType) ?? linkProperty.ClrType) == rootKeyProperties[0].ClrType
            && (foreignKeysToRoot.Count == 0
                || foreignKeysToRoot.Any(fk => fk.Properties.Count == 1 && fk.Properties[0] == linkProperty));

        if (!isValidLink || !rootRow.Values.TryGetValue(rootKeyProperties[0].Name, out var rootKeyValue))
        {
            throw new BusinessException(SyncErrorCodes.BootstrapPackageScopeMismatch)
                .WithData("EntityType", attachedEntityType.ClrType.FullName!)
                .WithData("LinkProperty", linkPropertyName ?? string.Empty);
        }

        return (BootstrapRowSerializer.ReadValue(rootKeyProperties[0], rootKeyValue), linkProperty!);
    }

    private static void EnsureLinkedToRoot(IEntityType attachedEntityType, IProperty linkProperty, BootstrapRow row, object? rootKey)
    {
        var linked = row.Values.TryGetValue(linkProperty.Name, out var value)
            && Equals(BootstrapRowSerializer.ReadValue(linkProperty, value), rootKey);

        if (!linked)
        {
            throw new BusinessException(SyncErrorCodes.BootstrapPackageScopeMismatch)
                .WithData("EntityType", attachedEntityType.ClrType.FullName!)
                .WithData("LinkProperty", linkProperty.Name);
        }
    }

    /// <summary>
    /// Kapsam kontrolü owned çocuklara da iner: menü/kampanya/reçetenin şube listesi bulutta bu
    /// şubeye daraltılır, ama içerik tel üzerinden geldiği için kutu bunu bir kez daha doğrular —
    /// listede komşu şube kalmışsa satır yazılmaz.
    /// </summary>
    private static void EnsureInScopeRecursive(IEntityType entityType, BootstrapRow row, BootstrapImportContext context)
    {
        var mismatch = BootstrapRowScope.FindMismatch(entityType, row, context.TenantId, context.OrganizationUnitId);

        if (mismatch == null)
        {
            return;
        }

        var exception = new BusinessException(SyncErrorCodes.BootstrapPackageScopeMismatch)
            .WithData("EntityType", mismatch.EntityType);

        throw mismatch.Field == "TenantId"
            ? exception.WithData("ExpectedTenantId", mismatch.Expected).WithData("ActualTenantId", mismatch.Actual)
            : exception.WithData("ExpectedOrganizationUnitId", mismatch.Expected).WithData("ActualOrganizationUnitId", mismatch.Actual);
    }
}

/// <param name="Applied">İşlenen satır sayısı (InsertOnly'de eklenmeyen mevcut satır dâhil).</param>
/// <param name="SkippedUnknownType">Kutunun tanımadığı kayıt türü olduğu için atlanan satır sayısı.</param>
/// <param name="UnknownEnumRecords">Tanımsız enum değeri taşıyıp olduğu gibi yazılan satır sayısı.</param>
public readonly record struct RowImportResult(long Applied, long SkippedUnknownType, long UnknownEnumRecords);

/// <summary>Bölümdeki bir satır kutuda zaten varsa ne yapılacağı.</summary>
public enum RowImportMode
{
    /// <summary>Gelen satır mevcut kaydın yerine yazılır.</summary>
    Upsert,

    /// <summary>
    /// Mevcut kayda dokunulmaz, yalnız eksik olan eklenir. Kopyalandıktan sonra yazarı şube olan
    /// kayıtlar içindir: gönderilmiş satınalma siparişinin teslim miktarı ve kapanışı.
    /// </summary>
    InsertOnly
}
