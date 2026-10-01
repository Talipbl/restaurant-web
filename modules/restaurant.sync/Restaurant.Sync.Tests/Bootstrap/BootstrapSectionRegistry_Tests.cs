using Restaurant.Sync.Bootstrap;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Xunit;

namespace Restaurant.Sync.Tests.Bootstrap;

/// <summary>
/// bkz. REST-319 - başlangıç paketi kapsamının MİMARİ testi.
///
/// <para>
/// Buradaki asıl test <see cref="Every_entity_must_be_classified"/>: yeni bir entity eklendiğinde
/// kapsam sınıflandırması yapılmadıysa bu test kırılır. Sebep, kapsamın default-deny olması —
/// "unutulmuş" bir entity sessizce ya eksik veri ya da <b>başka şubenin verisi</b> demektir ve
/// ikisi de üretimde ancak sahada fark edilir.
/// </para>
/// </summary>
public class BootstrapSectionRegistry_Tests
{
    /// <summary>
    /// Kapsam taramasına giren modüller. ABP'nin kendi tipleri (IdentityUser, Setting, …) bu
    /// listede DEĞİLDİR: onlar registry'de açıkça sınıflandırılır ama tarama onları aramaz —
    /// çerçevenin her entity'sini sınıflandırmak zorunda değiliz, yalnız kendi alanımızı.
    /// </summary>
    private static readonly string[] ScannedAssemblies =
    {
        "Restaurant.Order.Domain",
        "Restaurant.Product.Domain",
        "Restaurant.Inventory.Domain",
        "Restaurant.Recipe.Domain",
        "Restaurant.Shared.Domain",
        "Restaurant.Device.Domain",
        "Restaurant.Sync.Domain"
    };

    /// <summary>
    /// <b>Kapının kendisi.</b> Yeni bir entity yazıp kapsamını sınıflandırmayı unutursan burada
    /// kırılır ve hata mesajı ne yapman gerektiğini söyler.
    /// </summary>
    [Fact]
    public void Every_entity_must_be_classified()
    {
        var registry = new BootstrapSectionRegistry();

        var unclassified = DiscoverEntityTypes()
            .Where(type => !registry.IsClassified(type))
            .Select(type => type.FullName)
            .OrderBy(name => name)
            .ToList();

        unclassified.ShouldBeEmpty(
            "Bu entity'lerin başlangıç paketi kapsamı sınıflandırılmamış. BootstrapSectionRegistry'ye " +
            "Required/Optional/DependencyOnly/Excluded olarak ekle ve gerekçesini yaz " +
            $"(bkz. modules/restaurant.sync/BOOTSTRAP-SCOPE.md):{Environment.NewLine}" +
            string.Join(Environment.NewLine, unclassified));
    }

    /// <summary>
    /// Taramanın kendisi çalışıyor mu. Bu olmadan yukarıdaki test, hiçbir tip bulamadığı için de
    /// yeşil kalabilirdi — "boş küme her koşulu sağlar" yanılgısı.
    /// </summary>
    [Fact]
    public void Entity_discovery_should_actually_find_entities()
    {
        var discovered = DiscoverEntityTypes();

        discovered.Count.ShouldBeGreaterThan(40);
        discovered.ShouldContain(typeof(Restaurant.Order.Entities.Order));
        discovered.ShouldContain(typeof(Restaurant.Shared.Entities.CashSession));
    }

    /// <summary>Kayıt defterinin kendi tutarlılık kuralları ctor'da zorlanıyor mu.</summary>
    [Fact]
    public void Registry_should_be_internally_consistent()
    {
        var registry = new BootstrapSectionRegistry();

        registry.RegistrationCount.ShouldBeGreaterThan(40);

        // Pakete giren her kayıt sıra ve atomik grup taşır; hiçbiri gerekçesiz değildir.
        foreach (var entry in registry.Transferable)
        {
            entry.Sequence.ShouldBeGreaterThan(0);
            entry.AtomicGroup.ShouldBeGreaterThan(0);
            entry.Reason.ShouldNotBeNullOrWhiteSpace();
        }

        // Sıra benzersiz olmak zorunda DEĞİL (aynı bölümün parçaları paylaşabilir), ama
        // bölümler kendi içinde tek atomik gruba ait olmalı.
        foreach (var section in registry.Sections)
        {
            section.Entities.Select(x => x.AtomicGroup).Distinct().Count().ShouldBe(1);
        }
    }

    /// <summary>
    /// Kiracı/şube sınırının kayıt defterindeki izi: global query filtresi kapsamı VERMEYEN
    /// tipler <c>Manual</c> işaretli olmak zorunda. Bunlar filtreyi elle yazmayı gerektirir ve
    /// yanlış yazılırsa başka şubenin verisi pakete girer (P0).
    /// </summary>
    [Theory]
    [InlineData(typeof(Restaurant.Order.Entities.OrderSequence))]
    [InlineData(typeof(Restaurant.Order.Entities.Payment))]
    [InlineData(typeof(Restaurant.Inventory.Entities.StockTransfer))]
    [InlineData(typeof(Restaurant.Shared.Entities.BranchOperationState))]
    public void Entities_without_branch_query_filter_must_be_marked_manual(Type entityType)
    {
        var registry = new BootstrapSectionRegistry();

        registry.Resolve(entityType).Filter.ShouldBe(BootstrapScopeFilter.Manual);
    }

    /// <summary>
    /// Sırlar ve bulut altyapısı pakete GİREMEZ. Bu listenin sessizce <c>Required</c>'a dönmesi,
    /// çalınan bir kutunun kimlik materyalini taşıması demek olurdu.
    /// </summary>
    [Theory]
    [InlineData(typeof(Restaurant.Devices.Entities.BranchBox))]
    [InlineData(typeof(Restaurant.Devices.Entities.BranchBoxEnrollmentToken))]
    [InlineData(typeof(Restaurant.Sync.Entities.SyncCommandInbox))]
    [InlineData(typeof(Restaurant.Sync.Entities.SyncCommand))]
    [InlineData(typeof(Restaurant.Sync.Entities.SyncChangeOutbox))]
    [InlineData(typeof(Restaurant.Sync.Entities.SyncChangeFeedEntry))]
    [InlineData(typeof(Restaurant.Sync.Entities.SyncChangeFeedCheckpoint))]
    [InlineData(typeof(Restaurant.Sync.Entities.SyncChangeFeedInbox))]
    [InlineData(typeof(Restaurant.Shared.Entities.UserSessionLock))]
    public void Secrets_and_cloud_infrastructure_must_stay_excluded(Type entityType)
    {
        var registry = new BootstrapSectionRegistry();

        registry.Resolve(entityType).Kind.ShouldBe(BootstrapSectionKind.Excluded);
    }

    /// <summary>
    /// Reçete sürümleri pakette tam taşınır; katalog ise kendi tam snapshot kanalında gelir.
    /// </summary>
    [Theory]
    [InlineData(typeof(Restaurant.Recipes.RecipeVersion))]
    public void Recipe_history_must_be_required(Type entityType)
    {
        var registry = new BootstrapSectionRegistry();

        registry.Resolve(entityType).Kind.ShouldBe(BootstrapSectionKind.Required);
    }

    [Theory]
    [InlineData(typeof(Restaurant.Products.Entities.Product))]
    [InlineData(typeof(Restaurant.Products.Entities.ProductVariant))]
    [InlineData(typeof(Restaurant.Products.Entities.ProductComponent))]
    [InlineData(typeof(Restaurant.Products.Entities.ModifierIngredientDelta))]
    public void Catalog_must_use_the_external_snapshot_channel(Type entityType)
    {
        var registry = new BootstrapSectionRegistry();

        registry.Resolve(entityType).Kind.ShouldBe(BootstrapSectionKind.ExternalChannel);
    }

    [Fact]
    public void Product_cost_snapshots_must_remain_in_the_bootstrap_package()
    {
        var registration = new BootstrapSectionRegistry()
            .Resolve(typeof(Restaurant.Products.Entities.ProductCostSnapshot));

        registration.Kind.ShouldBe(BootstrapSectionKind.Optional);
        registration.SectionName.ShouldBe("CostSnapshots");
    }

    /// <summary>Sınıflandırılmamış tip sorulduğunda açık bir iş hatası döner, null değil.</summary>
    [Fact]
    public void Resolving_an_unclassified_type_should_throw()
    {
        var registry = new BootstrapSectionRegistry();

        Should.Throw<BusinessException>(() => registry.Resolve(typeof(string)))
            .Code.ShouldBe(SyncErrorCodes.BootstrapSectionNotClassified);
    }

    /// <summary>
    /// Manifest bölümleri uygulanacakları sırayla üretilmeli ve atomik gruplar bu sırayla
    /// ilerlemeli — FK bağımlılığı olan bir grup kendinden önce gelenden sonra uygulanamaz.
    /// </summary>
    [Fact]
    public void Sections_should_be_ordered_by_dependency()
    {
        var registry = new BootstrapSectionRegistry();
        var sections = registry.Sections;

        sections.Select(x => x.Sequence).ShouldBe(sections.Select(x => x.Sequence).OrderBy(x => x));
        sections.Select(x => x.AtomicGroup).ShouldBe(sections.Select(x => x.AtomicGroup).OrderBy(x => x));

        var orders = sections.Single(x => x.Name == "Orders");

        // Sipariş numarası sayacı siparişlerden önce: numara çakışmasını önleyen tek şey bu.
        sections.Single(x => x.Name == "OrderSequences").Sequence.ShouldBeLessThan(orders.Sequence);
    }

    /* ========================================
     * TARAMA
     * ======================================== */

    private static List<Type> DiscoverEntityTypes()
    {
        var types = new List<Type>();

        foreach (var assemblyName in ScannedAssemblies)
        {
            var assembly = Assembly.Load(assemblyName);

            types.AddRange(assembly
                .GetTypes()
                .Where(t => t is { IsClass: true, IsAbstract: false }
                            && typeof(IEntity).IsAssignableFrom(t)));
        }

        return types;
    }
}
