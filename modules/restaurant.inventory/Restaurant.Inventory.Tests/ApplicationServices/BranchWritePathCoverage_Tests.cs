using Restaurant.Inventory.Services;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Xunit;

namespace Restaurant.Inventory.Tests.ApplicationServices;

/// <summary>
/// <b>Guard kullanmayan şube yazma yolu kalmadığının kapısı.</b>
///
/// <para>
/// Davranış testi değil, <b>sınıflandırma kapısıdır</b> (aynı desen:
/// <c>BootstrapSectionRegistry_Tests.Every_entity_must_be_classified</c>): guard'ın unutulması
/// SESSİZDİR ve yalnız sahada, aktif kutulu şubeye buluttan yazılınca görünür. Yeni metot eklemek
/// burada bir karar vermeyi zorunlu kılar.
/// </para>
///
/// <para>
/// Guard'ın FİİLEN çalıştığını gösteren testler ayrı:
/// <c>InventoryBranchAuthority_Tests</c> (stok yolları) ve
/// <c>BranchSingleWriter_Tests</c> (kuralın kendisi).
/// </para>
/// </summary>
public class BranchWritePathCoverage_Tests
{
    private enum Coverage
    {
        /// <summary>Metot guard'ı kendisi çağırır.</summary>
        Direct,

        /// <summary>Bütün yazmaları guard'lı <c>InventoryManager</c> metotlarından geçer.</summary>
        ViaInventoryManager,

        /// <summary>Bilinçli muafiyet; gerekçesi burada yazılı.</summary>
        Exempt
    }

    /// <summary>
    /// Şubeye belge yazan uygulama servisleri. Salt okunur servisler (Supplier, Ingredient
    /// tanımları, raporlar) burada DEĞİL: onlar şubeye değil kiracıya ait tanım verisidir.
    /// </summary>
    private static readonly Type[] BranchDocumentServices =
    {
        typeof(GoodsReceiptAppService),
        typeof(StockCountAppService),
        typeof(StockTransferAppService),
        typeof(ProductionOrderAppService),
        typeof(SupplierReturnAppService),
        typeof(PurchaseOrderAppService)
    };

    /// <summary>
    /// Satınalma siparişi gönderilene kadar merkezin belgesidir; şube ondan sonra yazar.
    /// </summary>
    private const string PurchaseOrderBeforeSent =
        "Gönderim öncesi sipariş merkezin belgesidir; kutu bu durumdaki siparişi hiç almaz " +
        "ve yazmaz (spec 0005).";

    private static readonly Dictionary<string, (Coverage Coverage, string Reason)> Classification = new()
    {
        ["GoodsReceiptAppService.CreateAsync"] =
            (Coverage.Direct, "Belge başlığı ve satın alma siparişi, stok hareketinden ÖNCE yazılıyor."),

        ["StockCountAppService.CreateAsync"] =
            (Coverage.Direct, "Taslak sayım başlığı; hiç stok hareketi üretmez."),
        ["StockCountAppService.StartAsync"] =
            (Coverage.Direct, "Şubeyi DONDURUR; kilitli şubede ikinci bir kilit sahibi yaratırdı."),
        ["StockCountAppService.SetLineActualQuantityAsync"] =
            (Coverage.Direct, "Sayım satırı yazımı; stok hareketi onayda oluşur."),
        ["StockCountAppService.ApproveAsync"] =
            (Coverage.ViaInventoryManager, "Fark düzeltmeleri AddStock/ConsumeStock üzerinden geçer; " +
                                           "overrideBranchFreeze yalnız dondurmayı atlar (bkz. REST-321)."),
        ["StockCountAppService.CancelAsync"] =
            (Coverage.Exempt, "İptal bir ÇIKIŞ yoludur ve şubenin dondurmasını kaldırır. Guard'a " +
                              "bağlanırsa cutover sırasında açık kalan bir sayım kurtarılamaz hâle " +
                              "gelirdi - tam da bu story'nin kapattığı arıza sınıfı."),

        ["StockTransferAppService.CreateAsync"] =
            (Coverage.Direct, "Taslak transfer başlığı kaynak şubeye yazılır."),
        ["StockTransferAppService.SendAsync"] =
            (Coverage.Direct, "Satırsız transferde stok hareketi hiç oluşmaz; belge durumu yine değişir."),
        ["StockTransferAppService.ReceiveAsync"] =
            (Coverage.ViaInventoryManager, "Hedef şubeye AddStock; guard hedef şube için orada çalışır."),
        ["StockTransferAppService.CancelAsync"] =
            (Coverage.ViaInventoryManager, "Yoldaki mal kaynağa AddStock ile döner."),

        ["ProductionOrderAppService.CreateAsync"] =
            (Coverage.Direct, "Üretim emri başlığı; tüketim ve çıktı stok hareketleri sonra gelir."),

        ["SupplierReturnAppService.CreateAsync"] =
            (Coverage.Direct, "İade belgesi başlığı, stok iadesinden ÖNCE yazılır."),

        ["PurchaseOrderAppService.CreateAsync"] = (Coverage.Exempt, PurchaseOrderBeforeSent),
        ["PurchaseOrderAppService.UpdateHeaderAsync"] = (Coverage.Exempt, PurchaseOrderBeforeSent),
        ["PurchaseOrderAppService.AddLineAsync"] = (Coverage.Exempt, PurchaseOrderBeforeSent),
        ["PurchaseOrderAppService.UpdateLineAsync"] = (Coverage.Exempt, PurchaseOrderBeforeSent),
        ["PurchaseOrderAppService.RemoveLineAsync"] = (Coverage.Exempt, PurchaseOrderBeforeSent),
        ["PurchaseOrderAppService.DeleteAsync"] = (Coverage.Exempt, PurchaseOrderBeforeSent),
        ["PurchaseOrderAppService.SubmitForApprovalAsync"] = (Coverage.Exempt, PurchaseOrderBeforeSent),
        ["PurchaseOrderAppService.ApproveAsync"] = (Coverage.Exempt, PurchaseOrderBeforeSent),
        ["PurchaseOrderAppService.RevertToDraftAsync"] = (Coverage.Exempt, PurchaseOrderBeforeSent),
        ["PurchaseOrderAppService.MarkAsSentAsync"] =
            (Coverage.Exempt, "Gönderim merkezin son yazmasıdır; sipariş bu çağrıyla şubeye geçer " +
                              "ve kutuya ancak bundan sonra iner (spec 0005)."),
        ["PurchaseOrderAppService.CloseAsync"] =
            (Coverage.Direct, "Gönderilmiş siparişte guard yazmadan önce sorulur; gönderim öncesi kapatma yoktur."),
        ["PurchaseOrderAppService.CancelAsync"] =
            (Coverage.Direct, "Gönderilmiş siparişte guard sorulur; gönderim öncesi iptal merkezindir.")
    };

    /// <summary>
    /// <b>Kapının kendisi.</b> Şube belgesi yazan bir servise yeni bir mutasyon eklersen burada
    /// kırılır ve hata mesajı ne yapman gerektiğini söyler.
    /// </summary>
    [Fact]
    public void Every_branch_document_mutation_must_be_classified()
    {
        var unclassified = DiscoverMutations()
            .Where(name => !Classification.ContainsKey(name))
            .OrderBy(name => name)
            .ToList();

        unclassified.ShouldBeEmpty(
            "Bu metotlar şubeye yazıyor ama tek yazar guard'ı açısından sınıflandırılmamış. " +
            "Guard'ı çağır (Direct) ya da neden gerekmediğini yaz " +
            $"(bkz. REST-321, kabul kriteri 9):{Environment.NewLine}" +
            string.Join(Environment.NewLine, unclassified));
    }

    /// <summary>Kalkan sınıflandırma da çürür: silinen bir metot listede kalmamalı.</summary>
    [Fact]
    public void Classification_must_not_reference_methods_that_no_longer_exist()
    {
        var existing = DiscoverMutations().ToHashSet(StringComparer.Ordinal);

        var stale = Classification.Keys
            .Where(name => !existing.Contains(name))
            .OrderBy(name => name)
            .ToList();

        stale.ShouldBeEmpty(
            $"Bu metotlar artık yok; sınıflandırmadan çıkar:{Environment.NewLine}" +
            string.Join(Environment.NewLine, stale));
    }

    /// <summary>Muafiyet gerekçesiz verilemez.</summary>
    [Fact]
    public void Every_exemption_must_carry_a_reason()
    {
        Classification
            .Where(entry => entry.Value.Coverage == Coverage.Exempt)
            .ShouldAllBe(entry => entry.Value.Reason.Length > 40);
    }

    /// <summary>
    /// Mutasyon sayılan metotlar: okuma öneki taşımayan public örnek metotları. Önek listesi
    /// bilinçli olarak DAR - şüpheli bir isim mutasyon sayılır ve sınıflandırma ister.
    /// </summary>
    private static IEnumerable<string> DiscoverMutations()
    {
        string[] readPrefixes = { "Get", "Preview", "Find", "Check", "Calculate" };

        foreach (var type in BranchDocumentServices)
        {
            var methods = type
                .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(m => !m.IsSpecialName)
                .Where(m => typeof(Task).IsAssignableFrom(m.ReturnType))
                .Where(m => !readPrefixes.Any(prefix => m.Name.StartsWith(prefix, StringComparison.Ordinal)));

            foreach (var method in methods)
            {
                yield return $"{type.Name}.{method.Name}";
            }
        }
    }
}
