using Restaurant.Sync.Bootstrap;
using Shouldly;
using System.Linq;
using Volo.Abp.Domain.Entities;
using Xunit;

namespace Restaurant.Sync.Tests.Bootstrap;

/// <summary>
/// bkz. REST-319 - tanım kataloğunun kapsam kayıt defteriyle tutarlılığı (mimari test).
///
/// <para>
/// Katalog ile registry iki ayrı dosya; ayrışırlarsa ya bir tip yanlış bölümde taşınır ya da bir
/// bölüm yarım üretilir. Yarım bölüm en tehlikelisi: manifestte "tamam" görünür, Ready kapısı
/// onu yakalayamaz. Bu test o durumu imkânsız kılıyor.
/// </para>
/// </summary>
public class BootstrapExportDefinitions_Tests : SyncIntegrationTestBase
{
    [Fact]
    public void Every_definition_must_cover_exactly_the_root_types_of_its_registry_section()
    {
        var registry = new BootstrapSectionRegistry();
        var definitions = GetRequiredService<BootstrapExportDefinitions>();

        foreach (var sectionName in definitions.SectionNames)
        {
            var defined = definitions.TypesOf(sectionName).OrderBy(t => t.FullName).ToList();

            // Owned tipler (ör. OrderLine) kökleriyle birlikte gelir; tanımda ayrıca yer almaz. Ölçüt
            // "aggregate root" DEĞİL, "kendi tablosu var": Payment kök değil ama owned da değil
            // (REST-217) — ayrı kümeyle taşınmazsa sessizce kaybolurdu.
            var expected = registry.Transferable
                .Where(x => x.SectionName == sectionName
                            && !x.EntityType.IsDefined(typeof(Microsoft.EntityFrameworkCore.OwnedAttribute), inherit: false))
                .Select(x => x.EntityType)
                .OrderBy(t => t.FullName)
                .ToList();

            defined.ShouldBe(expected,
                $"'{sectionName}' bölümünün tanımı registry'deki kök tiplerle birebir eşleşmiyor " +
                "(yarım bölüm manifestte 'tamam' görünür).");
        }
    }

    /// <summary>
    /// Dışlanan ya da başka kanalın taşıdığı (kimlik) bölüm için tanım YAZILAMAZ — yazılırsa kutu
    /// zaten reddeder, ama bu hatayı üretim anında değil derleme sonrası ilk test koşusunda görmek
    /// istiyoruz.
    /// </summary>
    [Fact]
    public void Definitions_must_only_exist_for_transferable_sections()
    {
        var transferable = new BootstrapSectionRegistry().Sections.Select(x => x.Name).ToHashSet();

        GetRequiredService<BootstrapExportDefinitions>().SectionNames
            .ShouldAllBe(name => transferable.Contains(name));
    }

    /// <summary>Kimlik bölümleri pakete girmez; kimlik kanalı taşır (REST-319 karar b).</summary>
    [Theory]
    [InlineData(typeof(Volo.Abp.Identity.IdentityUser))]
    [InlineData(typeof(Volo.Abp.Identity.IdentityRole))]
    [InlineData(typeof(Volo.Abp.PermissionManagement.PermissionGrant))]
    [InlineData(typeof(Volo.Abp.Identity.OrganizationUnit))]
    [InlineData(typeof(Restaurant.Shared.Entities.UserPin))]
    public void Identity_types_must_travel_on_the_identity_channel(System.Type type)
    {
        var registry = new BootstrapSectionRegistry();

        registry.Resolve(type).Kind.ShouldBe(BootstrapSectionKind.ExternalChannel);
        registry.Transferable.ShouldNotContain(x => x.EntityType == type);
    }

    [Fact]
    public void Catalog_definition_must_be_removed_but_cost_snapshots_must_remain()
    {
        var definitions = GetRequiredService<BootstrapExportDefinitions>();

        definitions.Find("Catalog").ShouldBeNull();
        definitions.Find("CostSnapshots").ShouldNotBeNull();
        definitions.TypesOf("CostSnapshots")
            .ShouldContain(typeof(Restaurant.Products.Entities.ProductCostSnapshot));
    }
}
