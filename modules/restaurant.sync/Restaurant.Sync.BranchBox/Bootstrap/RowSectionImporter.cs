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
/// Bölüm içeriğini kutuya uygulayan GENEL importer; özel importer yalnız özel yazım gerektiren
/// bölümler içindir.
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
    /// Başlangıç paketi için katı uygulama: kutunun tanımadığı bir tip pakette varsa bölüm reddedilir.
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
        var unknownEnumRecords = 0L;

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

        var applied = 0L;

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

        return new RowImportResult(applied, skipped, unknownEnumRecords);
    }

    /// <summary>
    /// Bölümdeki tipleri yabancı anahtar bağımlılığına göre sıralar: bir tipin
    /// FK verdiği tip ondan ÖNCE yazılır. Owned çocukların yabancı anahtarları da köke sayılır
    /// (ör. <c>OrderLine</c> → <c>ProductVariant</c>).
    ///
    /// <para>
    /// Bölümün dışında kalan tipler bağımlılık sayılmaz: onlar ya daha önceki bir bölümde
    /// yazılmıştır ya da kutuda zaten vardır. Çözülemeyen bir döngü kalırsa (karşılıklı FK)
    /// kalan tipler paketteki sırasıyla yazılır — sıralama bir iyileştirmedir, kapı değil.
    /// </para>
    /// </summary>
    public async Task<List<(Type Type, List<BootstrapRow> Rows)>> SortByDependencyAsync(
        List<(Type Type, List<BootstrapRow> Rows)> targets)
    {
        var dependencies = new Dictionary<Type, HashSet<Type>>();

        foreach (var (type, _) in targets)
        {
            var dbContext = await BootstrapDbContextResolver.GetDbContextAsync(_serviceProvider, type);
            dependencies[type] = CollectPrincipals(dbContext.Model.FindEntityType(type)!, type);
        }

        var remaining = new List<(Type Type, List<BootstrapRow> Rows)>(targets);
        var ordered = new List<(Type Type, List<BootstrapRow> Rows)>(targets.Count);
        var written = new HashSet<Type>();

        while (remaining.Count > 0)
        {
            var ready = remaining
                .Where(x => dependencies[x.Type].All(d => written.Contains(d) || !dependencies.ContainsKey(d)))
                .ToList();

            if (ready.Count == 0)
            {
                ordered.AddRange(remaining);
                break;
            }

            foreach (var target in ready)
            {
                ordered.Add(target);
                written.Add(target.Type);
                remaining.Remove(target);
            }
        }

        return ordered;
    }

    /// <summary>Tipin (owned çocukları dâhil) FK verdiği kök tipler; kendine referans sayılmaz.</summary>
    private static HashSet<Type> CollectPrincipals(IEntityType entityType, Type root)
    {
        var principals = new HashSet<Type>();

        Collect(entityType);

        return principals;

        void Collect(IEntityType current)
        {
            foreach (var foreignKey in current.GetForeignKeys())
            {
                var principal = foreignKey.PrincipalEntityType;

                if (!principal.IsOwned() && principal.ClrType != root)
                {
                    principals.Add(principal.ClrType);
                }
            }

            foreach (var navigation in current.GetNavigations().Where(n => n.TargetEntityType.IsOwned()))
            {
                Collect(navigation.TargetEntityType);
            }
        }
    }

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

    /// <summary>
    /// Kapsam kontrolü owned çocuklara da iner: menü/kampanya/reçetenin şube listesi bulutta bu
    /// şubeye daraltılır, ama içerik tel üzerinden geldiği için kutu bunu bir kez daha doğrular —
    /// listede komşu şube kalmışsa satır yazılmaz.
    /// </summary>
    private static void EnsureInScopeRecursive(IEntityType entityType, BootstrapRow row, BootstrapImportContext context)
    {
        EnsureInScope(entityType, row, context);

        foreach (var (navigationName, children) in row.Owned)
        {
            var target = entityType.FindNavigation(navigationName)?.TargetEntityType;

            if (target == null)
            {
                continue;
            }

            foreach (var child in children)
            {
                EnsureInScopeRecursive(target, child, context);
            }
        }
    }

    private static void EnsureInScope(IEntityType entityType, BootstrapRow row, BootstrapImportContext context)
    {
        if (TryRead<Guid?>(entityType, row, "TenantId", out var tenantId) && tenantId != context.TenantId)
        {
            throw new BusinessException(SyncErrorCodes.BootstrapPackageScopeMismatch)
                .WithData("EntityType", entityType.ClrType.Name)
                .WithData("ExpectedTenantId", context.TenantId)
                .WithData("ActualTenantId", tenantId);
        }

        if (TryRead<Guid>(entityType, row, "OrganizationUnitId", out var organizationUnitId)
            && organizationUnitId != context.OrganizationUnitId)
        {
            throw new BusinessException(SyncErrorCodes.BootstrapPackageScopeMismatch)
                .WithData("EntityType", entityType.ClrType.Name)
                .WithData("ExpectedOrganizationUnitId", context.OrganizationUnitId)
                .WithData("ActualOrganizationUnitId", organizationUnitId);
        }
    }

    private static bool TryRead<T>(IEntityType entityType, BootstrapRow row, string propertyName, out T? value)
    {
        value = default;

        var property = entityType.FindProperty(propertyName);

        if (property == null || !row.Values.TryGetValue(propertyName, out var element))
        {
            return false;
        }

        value = (T?)BootstrapRowSerializer.ReadValue(property, element);
        return true;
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
