using Microsoft.EntityFrameworkCore;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Bootstrap.Payloads;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Entities;

namespace Restaurant.Sync.Bootstrap;

/// <summary>
/// bkz. REST-319 - bölümü oluşturan tek bir entity kümesi: tip + kapsam filtresi.
/// </summary>
public interface IBootstrapEntitySet
{
    Type EntityType { get; }

    Task<List<BootstrapRow>> ReadAsync(IServiceProvider serviceProvider, BootstrapExportContext context);
}

/// <summary>
/// bkz. REST-319 - tipli entity kümesi. Filtre <b>kapsamın kendisidir</b>: global query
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
/// bkz. REST-319 - bölümü entity kümelerinden üreten ortak taban.
///
/// <para>
/// <b>Global filtreler bilerek kapalı.</b> Soft-delete filtresi açık kalsaydı geçmiş siparişin
/// gösterdiği silinmiş ürün pakete girmez, eski sipariş ekranı bozulurdu (kabul kriteri 9).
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
}

/// <summary>
/// bkz. REST-319 - <see cref="BootstrapExportDefinitions"/>'taki bir tanımı çalıştıran adaptör.
/// Bölüm başına ayrı sınıf yazılmadı: yirmi küçük sınıfı tek dosyada toplamak, Faz 2'de
/// mimari testin yakaladığı "tip başka tipin dosyasında" tuzağını (<c>Device</c>) yeniden kurardı.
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
