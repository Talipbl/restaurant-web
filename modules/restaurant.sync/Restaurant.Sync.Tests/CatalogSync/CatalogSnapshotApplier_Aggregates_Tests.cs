using Restaurant.Order.Entities;
using Restaurant.Products.Entities;
using Restaurant.Products.Enums;
using Restaurant.Shared.Data;
using Restaurant.Shared.Enums;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Runtime;
using Shouldly;
using System;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Sync.Tests.CatalogSync;

/// <summary>
/// bkz. REST-296 dilim 2 - ürün ailesi dışındaki aggregate'lerin uygulanması: menü, kampanya,
/// modifiye grupları ve masalar.
///
/// Bunların ortak zorluğu owned koleksiyonlar: <c>CampaignProductVariant</c> gibi ilişki
/// satırları kökün parçası olarak map'lenmiş, kendi audit alanları yok ve kimlikleri iki tarafta
/// farklı. Bu yüzden birleştirilmez, BÜTÜN OLARAK YENİLENİR - testlerin doğruladığı da budur.
/// </summary>
public class CatalogSnapshotApplier_Aggregates_Tests : SyncIntegrationTestBase
{
    private readonly ICatalogSnapshotApplier _applier;
    private readonly ICurrentOrganizationUnit _currentOu;

    private static readonly Guid Branch = Guid.Parse("33333333-3333-3333-3333-333333333333");

    public CatalogSnapshotApplier_Aggregates_Tests()
    {
        _applier = GetRequiredService<ICatalogSnapshotApplier>();
        _currentOu = GetRequiredService<ICurrentOrganizationUnit>();
    }

    /* ========================================
     * MENÜ
     * ======================================== */

    [Fact]
    public async Task Should_Apply_Menu_With_Items_And_Channels()
    {
        var menuId = Guid.NewGuid();
        var variantId = Guid.NewGuid();
        var itemId = Guid.NewGuid();

        var snapshot = Empty();
        snapshot.Menus.Add(new CatalogMenuDto
        {
            Id = menuId,
            Name = "Öğle Menüsü",
            Code = "OGLE",
            IsActive = true,
            SalesChannels = { SalesChannel.InStore },
            Items = { new CatalogMenuItemDto { Id = itemId, ProductVariantId = variantId, DisplayOrder = 1 } }
        });

        await ApplyAsync(snapshot);

        await WithUnitOfWorkAsync(async () =>
        {
            var menus = GetRequiredService<IRepository<Menu, Guid>>();
            var menu = await menus.FindAsync(menuId);

            menu.ShouldNotBeNull();
            menu!.Name.ShouldBe("Öğle Menüsü");
            menu.SalesChannels.ShouldContain(c => c.Channel == SalesChannel.InStore);
            // Şube listesi snapshot'ta gelmez; kutu onu KENDİ şubesiyle doldurur.
            menu.OrganizationUnits.ShouldContain(o => o.OrganizationUnitId == Branch);

            var items = GetRequiredService<IRepository<MenuItem, Guid>>();
            var item = await items.FindAsync(itemId);
            item.ShouldNotBeNull();
            item!.ProductVariantId.ShouldBe(variantId);
        });
    }

    /* ========================================
     * KAMPANYA
     * ======================================== */

    [Fact]
    public async Task Should_Apply_Campaign_With_Its_Relations()
    {
        var campaignId = Guid.NewGuid();
        var variantId = Guid.NewGuid();

        var snapshot = Empty();
        snapshot.Campaigns.Add(CampaignDto(campaignId, "Kampanya", 10m, variantId));

        await ApplyAsync(snapshot);

        await WithUnitOfWorkAsync(async () =>
        {
            var campaigns = GetRequiredService<IRepository<Campaign, Guid>>();
            var campaign = await campaigns.FindAsync(campaignId);

            campaign.ShouldNotBeNull();
            campaign!.DiscountValue.ShouldBe(10m);
            campaign.ProductVariants.ShouldContain(v => v.ProductVariantId == variantId);
            campaign.OrganizationUnits.ShouldContain(o => o.OrganizationUnitId == Branch);
        });
    }

    /// <summary>
    /// Merkezde kampanyanın kapsamı daraltılınca kutudaki eski ilişkiler KALMAMALI. Owned
    /// satırların kimliği iki tarafta farklı olduğu için birleştirme değil, bütün olarak
    /// yenileme yapılır; bu test onun gözlemlenebilir sonucudur.
    /// </summary>
    [Fact]
    public async Task Reapplying_A_Campaign_Should_Replace_Its_Relations_Not_Accumulate()
    {
        var campaignId = Guid.NewGuid();
        var firstVariant = Guid.NewGuid();
        var secondVariant = Guid.NewGuid();

        var first = Empty();
        first.Campaigns.Add(CampaignDto(campaignId, "Kampanya", 10m, firstVariant));
        await ApplyAsync(first);

        var second = Empty();
        second.Campaigns.Add(CampaignDto(campaignId, "Kampanya", 10m, secondVariant));
        await ApplyAsync(second);

        await WithUnitOfWorkAsync(async () =>
        {
            var campaigns = GetRequiredService<IRepository<Campaign, Guid>>();
            var campaign = await campaigns.FindAsync(campaignId);

            campaign!.ProductVariants.Count.ShouldBe(1);
            campaign.ProductVariants.ShouldContain(v => v.ProductVariantId == secondVariant);
            campaign.ProductVariants.ShouldNotContain(v => v.ProductVariantId == firstVariant);
        });
    }

    /* ========================================
     * MODİFİYE GRUPLARI
     * ======================================== */

    [Fact]
    public async Task Should_Apply_Modifier_Group_With_Branch_Availability()
    {
        var groupId = Guid.NewGuid();
        var optionId = Guid.NewGuid();
        var ingredientDefinitionId = Guid.NewGuid();

        var snapshot = Empty();
        snapshot.ModifierGroups.Add(new CatalogModifierGroupDto
        {
            Id = groupId,
            Name = "Ekstra",
            Code = "EKSTRA",
            IsActive = true,
            SelectionType = ModifierSelectionType.Multi,
            Options =
            {
                new CatalogModifierOptionDto
                {
                    Id = optionId,
                    Name = "Peynir",
                    IsAvailableForSale = true,
                    ExtraCharge = 15m,
                    IngredientDeltas =
                    {
                        new CatalogModifierIngredientDeltaDto
                        {
                            IngredientDefinitionId = ingredientDefinitionId,
                            DeltaQuantity = 0.25m,
                            UnitCode = "kg"
                        }
                    }
                }
            }
        });

        await ApplyAsync(snapshot);

        await WithUnitOfWorkAsync(async () =>
        {
            var options = GetRequiredService<IRepository<ModifierOption, Guid>>();
            var option = await options.FindAsync(optionId);
            option.ShouldNotBeNull();
            option!.IngredientDeltas.ShouldHaveSingleItem();
            option.IngredientDeltas.Single().IngredientDefinitionId.ShouldBe(ingredientDefinitionId);
            option.IngredientDeltas.Single().DeltaQuantity.ShouldBe(0.25m);

            var availability = GetRequiredService<IRepository<ModifierOptionOrganizationUnit, Guid>>();
            var query = await availability.GetQueryableAsync();
            var row = query.FirstOrDefault(x => x.ModifierOptionId == optionId);

            row.ShouldNotBeNull();
            row!.ExtraCharge.ShouldBe(15m);
            row.IsAvailableForSale.ShouldBeTrue();
            row.OrganizationUnitId.ShouldBe(Branch);
        });
    }

    /* ========================================
     * MASA
     * ======================================== */

    /// <summary>
    /// Masa iner ama <c>IsOccupied</c> İNMEZ: masanın dolu olup olmadığı şubenin kendi anlık
    /// durumudur ve buluttan gelen katalog onu ezmemelidir.
    /// </summary>
    [Fact]
    public async Task Should_Apply_Table_Without_Touching_Occupancy()
    {
        var tableId = Guid.NewGuid();

        var snapshot = Empty();
        snapshot.Tables.Add(new CatalogTableDto { Id = tableId, Number = "12", Zone = "Bahçe" });

        await ApplyAsync(snapshot);

        await WithUnitOfWorkAsync(async () =>
        {
            var tables = GetRequiredService<IRepository<Table, Guid>>();
            var table = await tables.FindAsync(tableId);

            table.ShouldNotBeNull();
            table!.Number.ShouldBe("12");
            table.Zone.ShouldBe("Bahçe");
            table.OrganizationUnitId.ShouldBe(Branch);
            table.IsOccupied.ShouldBeFalse();
        });
    }

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    private async Task ApplyAsync(CatalogSnapshotDto snapshot)
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Branch);
            await _applier.ApplyAsync(snapshot);
        });
    }

    private static CatalogSnapshotDto Empty()
    {
        return new CatalogSnapshotDto
        {
            Accepted = true,
            IsFullSnapshot = true,
            ServerTime = DateTime.Now,
            Version = DateTime.Now
        };
    }

    private static CatalogCampaignDto CampaignDto(Guid id, string name, decimal discount, Guid variantId)
    {
        return new CatalogCampaignDto
        {
            Id = id,
            Name = name,
            Code = $"KMP-{id:N}"[..12],
            DiscountType = CampaignDiscountType.Percentage,
            DiscountValue = discount,
            IsActive = true,
            SalesChannels = { SalesChannel.InStore },
            ProductVariantIds = { variantId }
        };
    }
}
