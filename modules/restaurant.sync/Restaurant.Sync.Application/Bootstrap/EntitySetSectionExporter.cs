using Microsoft.EntityFrameworkCore;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Bootstrap.Payloads;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Entities;

namespace Restaurant.Sync.Bootstrap;

/// <summary>
/// Bölümü oluşturan tek bir entity kümesi: tip + kapsam filtresi.
/// </summary>
public interface IBootstrapEntitySet
{
    Type EntityType { get; }

    /// <summary>
    /// Kümenin satırları bir köke bağlıysa kökün tipi; bağsız (kendisi kök) kümede <c>null</c>.
    /// Yalnız başlangıç paketinin kök grup akışı kullanır (<see cref="EntitySetSectionExporter.ExportForPackageAsync"/>).
    /// </summary>
    Type? AttachedRootType { get; }

    /// <summary>Satırı köke bağlayan alanın EF adı; bağsız kümede <c>null</c>.</summary>
    string? LinkProperty { get; }

    Task<List<BootstrapRow>> ReadAsync(IServiceProvider serviceProvider, BootstrapExportContext context);
}

/// <summary>
/// Tipli entity kümesi. Filtre <b>kapsamın kendisidir</b>: global query
/// filtreleri bölüm üretimi sırasında kapalıdır (bkz. <see cref="EntitySetSectionExporter"/>),
/// yani burada yazılmayan bir şube/kiracı koşulu hiç uygulanmaz.
///
/// <para>
/// Filtre <see cref="DbContext"/>'i de alabilir: bazı kümeler başka bir kümenin kapsamına
/// bağlıdır. Kasa hareketi, kendi oturumu pakete girdiyse girer — ikisini ayrı ayrı tarihle
/// kesmek, oturumu dışarıda kalmış bir hareketi pakete koyar ve kutuda FK ihlali üretir.
/// </para>
/// </summary>
public sealed class BootstrapEntitySet<TEntity> : IBootstrapEntitySet
    where TEntity : class, IEntity
{
    private readonly Func<DbContext, IQueryable<TEntity>, BootstrapExportContext, IQueryable<TEntity>> _filter;

    public BootstrapEntitySet(Func<IQueryable<TEntity>, BootstrapExportContext, IQueryable<TEntity>> filter)
        : this((_, query, context) => filter(query, context))
    {
    }

    public BootstrapEntitySet(Func<DbContext, IQueryable<TEntity>, BootstrapExportContext, IQueryable<TEntity>> filter)
    {
        _filter = filter;
    }

    private Func<BootstrapRow, BootstrapExportContext, BootstrapRow>? _rowTransform;

    public Type EntityType => typeof(TEntity);

    public Type? AttachedRootType { get; private set; }

    public string? LinkProperty { get; private set; }

    /// <summary>
    /// Satır serileştirildikten SONRA uygulanan dönüşüm. Kök sorguyla ifade edilemeyen kapsam
    /// daraltması içindir: menü/kampanya/reçetenin owned şube listesi komşu şubelerin kimliklerini
    /// taşır ve kutuya yalnız bu şubeyle gitmelidir (bkz. <c>BootstrapExportDefinitions</c>).
    /// </summary>
    public BootstrapEntitySet<TEntity> WithRowTransform(Func<BootstrapRow, BootstrapExportContext, BootstrapRow> transform)
    {
        _rowTransform = transform;
        return this;
    }

    /// <summary>
    /// Kümenin satırlarını <typeparamref name="TRoot"/> köküne bağlar: başlangıç paketinde her satır,
    /// <paramref name="linkProperty"/> alanının gösterdiği kökle aynı grupta gider ve kutuda aynı
    /// partide yazılır. Kümenin filtresi kapsamı yine kendisi kurar; bağ yalnız gruplamadır.
    /// </summary>
    public BootstrapEntitySet<TEntity> AttachedTo<TRoot>(string linkProperty)
        where TRoot : class, IEntity
    {
        AttachedRootType = typeof(TRoot);
        LinkProperty = linkProperty;
        return this;
    }

    public async Task<List<BootstrapRow>> ReadAsync(IServiceProvider serviceProvider, BootstrapExportContext context)
    {
        var dbContext = await BootstrapDbContextResolver.GetDbContextAsync(serviceProvider, typeof(TEntity));

        // İzlenen (tracked) okuma: satırlar EF entry'si üzerinden serileştirildiği için owned
        // çocuklar ve backing field'lar EF'in gözünden okunmalı.
        var entities = await _filter(dbContext, dbContext.Set<TEntity>(), context).ToListAsync();

        var keyProperties = dbContext.Model.FindEntityType(typeof(TEntity))!.FindPrimaryKey()!.Properties;

        // Sıra deterministik olmalı: aynı veri her üretimde aynı byte'ları vermeli ki chunk
        // özeti tutsun.
        return entities
            .Select(e => BootstrapRowSerializer.ToRow(dbContext.Entry(e)))
            .Select(row => _rowTransform == null ? row : _rowTransform(row, context))
            .OrderBy(row => string.Join("|", keyProperties.Select(p => row.Values[p.Name].GetRawText())),
                StringComparer.Ordinal)
            .ToList();
    }
}

/// <summary>
/// Bölümü entity kümelerinden üreten ortak taban.
///
/// <para>
/// <b>Global filtreler bilerek kapalı.</b> Soft-delete filtresi açık kalsaydı geçmiş siparişin
/// gösterdiği silinmiş ürün pakete girmez, eski sipariş ekranı bozulurdu.
/// Şube filtresi açık kalsaydı üretimi başlatan yöneticinin o anki şubesi satırları sessizce
/// gizler ya da gösterirdi — kapsam çağıranın oturumuna değil pakete bağlı olmalı.
/// </para>
/// </summary>
public abstract class EntitySetSectionExporter : IBootstrapSectionExporter
{
    private readonly IServiceProvider _serviceProvider;
    private readonly IDataFilter _dataFilter;

    protected EntitySetSectionExporter(IServiceProvider serviceProvider, IDataFilter dataFilter)
    {
        _serviceProvider = serviceProvider;
        _dataFilter = dataFilter;
    }

    public abstract string SectionName { get; }

    protected abstract IEnumerable<IBootstrapEntitySet> Sets { get; }

    public async Task<BootstrapSectionPayload> ExportAsync(BootstrapExportContext context)
    {
        var content = new BootstrapSectionContent();

        using (_dataFilter.Disable<ISoftDelete>())
        using (_dataFilter.Disable<IMultiOrganizationUnit>())
        {
            foreach (var set in Sets)
            {
                content.Entities[set.EntityType.FullName!] = await set.ReadAsync(_serviceProvider, context);
            }
        }

        var bytes = JsonSerializer.SerializeToUtf8Bytes(content, BootstrapJson.Options);

        return new BootstrapSectionPayload(content.CountRootRows(), bytes);
    }

    /// <summary>
    /// Bölümü başlangıç paketinin kök grup akışı olarak yazar (<see cref="BootstrapRootGroupStream"/>).
    /// Kümeler <see cref="ExportAsync"/> ile aynı filtrelerle okunur; bağlı satırlar köklerinin grubuna
    /// girer. Kök tipleri yabancı anahtar sırasıyla, kökler ve bağlı satırlar anahtar metniyle sıralıdır:
    /// aynı veri her üretimde aynı baytları verir.
    ///
    /// <para>
    /// Kökü bölümde olmayan bağlı satır üretimi durdurur: kutu onu hiçbir partiye koyamaz, kökünden
    /// ayrı yazılması ise kutuda FK ihlali demektir.
    /// </para>
    /// </summary>
    /// <returns>Okunan satır sayısı (kökler + bağlı satırlar; owned çocuklar sayılmaz).</returns>
    public async Task<long> ExportForPackageAsync(BootstrapExportContext context, Stream output)
    {
        var sets = Sets.ToList();
        var read = new Dictionary<IBootstrapEntitySet, List<BootstrapRow>>();

        using (_dataFilter.Disable<ISoftDelete>())
        using (_dataFilter.Disable<IMultiOrganizationUnit>())
        {
            foreach (var set in sets)
            {
                read[set] = await set.ReadAsync(_serviceProvider, context);
            }
        }

        var rootSets = await BootstrapTypeOrder.SortAsync(
            _serviceProvider, sets.Where(x => x.AttachedRootType == null).ToList(), x => x.EntityType);

        var linkedRootTypes = sets.Select(x => x.AttachedRootType).OfType<Type>().ToHashSet();
        var groups = new Dictionary<Type, List<BootstrapRootGroup>>();
        var groupsByKey = new Dictionary<(Type Type, string Key), BootstrapRootGroup>();

        foreach (var rootSet in rootSets)
        {
            var keyProperty = linkedRootTypes.Contains(rootSet.EntityType)
                ? await GetSingleKeyPropertyAsync(rootSet.EntityType)
                : null;
            var list = new List<BootstrapRootGroup>(read[rootSet].Count);

            foreach (var row in read[rootSet])
            {
                var group = new BootstrapRootGroup { Type = rootSet.EntityType.FullName!, Row = row };
                list.Add(group);

                if (keyProperty != null)
                {
                    groupsByKey[(rootSet.EntityType, row.Values[keyProperty].GetRawText())] = group;
                }
            }

            groups[rootSet.EntityType] = list;
        }

        // Bağlı kümeler bildirim sırasıyla eklenir; satırlar ReadAsync'in anahtar sırasını korur.
        foreach (var attachedSet in sets.Where(x => x.AttachedRootType != null))
        {
            if (!groups.ContainsKey(attachedSet.AttachedRootType!))
            {
                throw new InvalidOperationException(
                    $"'{SectionName}' bölümünde '{attachedSet.EntityType.Name}' kümesinin bağlandığı " +
                    $"'{attachedSet.AttachedRootType!.Name}' kök kümesi yok.");
            }

            foreach (var row in read[attachedSet])
            {
                if (!row.Values.TryGetValue(attachedSet.LinkProperty!, out var link)
                    || !groupsByKey.TryGetValue((attachedSet.AttachedRootType!, link.GetRawText()), out var group))
                {
                    throw new InvalidOperationException(
                        $"'{SectionName}' bölümünde '{attachedSet.EntityType.Name}' satırının " +
                        $"'{attachedSet.LinkProperty}' alanının gösterdiği kök bölümde yok.");
                }

                var attached = group.Attached.LastOrDefault();

                if (attached == null || attached.Type != attachedSet.EntityType.FullName)
                {
                    attached = new BootstrapAttachedRows
                    {
                        Type = attachedSet.EntityType.FullName!,
                        LinkProperty = attachedSet.LinkProperty!
                    };
                    group.Attached.Add(attached);
                }

                attached.Rows.Add(row);
            }
        }

        foreach (var rootSet in rootSets)
        {
            foreach (var group in groups[rootSet.EntityType])
            {
                await BootstrapRootGroupStream.WriteAsync(output, group);
            }
        }

        return read.Values.Sum(rows => (long)rows.Count);
    }

    private async Task<string> GetSingleKeyPropertyAsync(Type rootType)
    {
        var dbContext = await BootstrapDbContextResolver.GetDbContextAsync(_serviceProvider, rootType);
        var keyProperties = dbContext.Model.FindEntityType(rootType)!.FindPrimaryKey()!.Properties;

        // Bağ tek alanla kurulur; bileşik anahtarlı kök bu biçimde bağlanamaz.
        return keyProperties.Count == 1
            ? keyProperties[0].Name
            : throw new InvalidOperationException(
                $"'{rootType.Name}' kökünün anahtarı tek alan değil; bağlı kümeler ona bağlanamaz.");
    }
}

/// <summary>
/// <see cref="BootstrapExportDefinitions"/>'taki bir tanımı çalıştıran adaptör. Bölüm başına ayrı
/// sınıf yazılmadı: yirmi küçük sınıfı tek dosyada toplamak, mimari testin yakaladığı "tip başka
/// tipin dosyasında" tuzağını yeniden kurardı.
/// </summary>
public sealed class DefinitionSectionExporter : EntitySetSectionExporter
{
    private readonly IReadOnlyList<IBootstrapEntitySet> _sets;

    public DefinitionSectionExporter(
        string sectionName,
        IReadOnlyList<IBootstrapEntitySet> sets,
        IServiceProvider serviceProvider,
        IDataFilter dataFilter)
        : base(serviceProvider, dataFilter)
    {
        SectionName = sectionName;
        _sets = sets;
    }

    public override string SectionName { get; }

    protected override IEnumerable<IBootstrapEntitySet> Sets => _sets;
}
