using Restaurant.Inventory;
using Restaurant.Inventory.Entities;
using Restaurant.Sync.Definition;
using System;
using System.Collections.Generic;
using System.Linq;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Sync.Bootstrap;

/// <summary>
/// Tanım kanalının bootstrap paketinden farklı kapsamla ürettiği bölümler.
///
/// <para>
/// Bölüm adları bootstrap kayıt defterindekilerle aynıdır; kutudaki importer tipin kayıtlı bölümünü
/// karşılaştırır. Kapsam farklıdır: paket yalnız belgelerin gösterdiği tedarikçileri ve geçmiş
/// penceresindeki siparişleri taşır, kanal ise kiracının bütün tedarikçilerini ve şubenin
/// gönderilmiş siparişlerini taşır.
/// </para>
///
/// <para>
/// <b>Yalnız gönderilmiş sipariş.</b> Mal kabul yalnız bu durumda yapılabilir ve bu durumdan sonra
/// siparişin yazarı şubedir. Kutu bu bölümü yalnız eksik siparişleri eklemek için kullanır, mevcut
/// siparişe dokunmaz (bkz. <c>DefinitionSnapshotApplier</c>).
/// </para>
/// </summary>
public class DefinitionChannelSections : ITransientDependency
{
    private static readonly IReadOnlyDictionary<string, IBootstrapEntitySet[]> Definitions =
        new Dictionary<string, IBootstrapEntitySet[]>(StringComparer.Ordinal)
        {
            // Silinmiş tedarikçi de gider: exporter soft-delete filtresini kapatır, kutu satırı
            // IsDeleted=true ile yazar.
            [DefinitionSyncConsts.SuppliersSection] = new IBootstrapEntitySet[]
            {
                new BootstrapEntitySet<Supplier>((q, c) => q.Where(x => x.TenantId == c.TenantId)),
                new BootstrapEntitySet<SupplierIngredient>((q, c) => q.Where(x => x.TenantId == c.TenantId))
            },

            [DefinitionSyncConsts.PurchaseOrdersSection] = new IBootstrapEntitySet[]
            {
                new BootstrapEntitySet<PurchaseOrder>((q, c) => q.Where(x =>
                    x.TenantId == c.TenantId
                    && x.OrganizationUnitId == c.OrganizationUnitId
                    && x.Status == PurchaseOrderStatus.Sent
                    && !x.IsDeleted))
            },

            // Transferin iki yazarı var: gönderilmiş transfer hedef kutuya teslim ve iptal için, kapanmış
            // transfer kaynak kutuya sonucu için iner. Taslak kaynağın çalışma belgesidir, inmez.
            [DefinitionSyncConsts.StockTransfersSection] = new IBootstrapEntitySet[]
            {
                new BootstrapEntitySet<StockTransfer>((q, c) =>
                {
                    var closedSince = c.BaselineWatermark.AddDays(-DefinitionSyncConsts.ClosedTransferWindowDays);

                    return q.Where(x =>
                        x.TenantId == c.TenantId
                        && (x.SourceOrganizationUnitId == c.OrganizationUnitId || x.DestinationOrganizationUnitId == c.OrganizationUnitId)
                        && !x.IsDeleted
                        && (x.Status == StockTransferStatus.Sent
                            || (x.Status == StockTransferStatus.Received && x.ReceivedAt >= closedSince)
                            || (x.Status == StockTransferStatus.Cancelled && x.CancelledAt >= closedSince)));
                })
            }
        };

    private readonly IServiceProvider _serviceProvider;
    private readonly IDataFilter _dataFilter;

    public DefinitionChannelSections(IServiceProvider serviceProvider, IDataFilter dataFilter)
    {
        _serviceProvider = serviceProvider;
        _dataFilter = dataFilter;
    }

    /// <summary>Bölümün exporter'ı; kanala özgü bir tanım yoksa <c>null</c>.</summary>
    public IBootstrapSectionExporter? Find(string sectionName) =>
        Definitions.TryGetValue(sectionName, out var sets)
            ? new DefinitionSectionExporter(sectionName, sets, _serviceProvider, _dataFilter)
            : null;
}
