using Restaurant.Products.Entities;
using Restaurant.Products.Enums;
using Restaurant.Shared.Enums;
using Shouldly;
using System;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Sync.Tests.CatalogSync;

/// <summary>
/// bkz. REST-296 - deltanın en kırılgan varsayımının ölçümü.
///
/// Katalog deltası kökün <c>LastModificationTime</c>'ına dayanıyor ve kampanyanın ilişkileri
/// owned koleksiyonlar (ayrı tablolar). Eğer YALNIZCA ilişki değiştiğinde kök satırı "modified"
/// sayılmıyorsa, kampanyanın kapsamının daralması kutuya HİÇ GİTMEZ ve şube kaldırılmış bir
/// indirimi uygulamaya devam eder. Bu test o varsayımı doğrudan ölçer.
/// </summary>
public class OwnedCollectionTouch_Tests : SyncIntegrationTestBase
{
    private readonly IRepository<Campaign, Guid> _campaigns;

    public OwnedCollectionTouch_Tests()
    {
        _campaigns = GetRequiredService<IRepository<Campaign, Guid>>();
    }

    [Fact]
    public async Task Changing_Only_An_Owned_Relation_Should_Advance_The_Root_Timestamp()
    {
        var campaignId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            var campaign = new Campaign(
                campaignId, "Kapsam Testi", $"KMP-{campaignId:N}"[..12],
                CampaignDiscountType.Percentage, 10m);

            campaign.SalesChannels.Add(new CampaignSalesChannel(SalesChannel.InStore));
            campaign.ProductVariants.Add(new CampaignProductVariant(Guid.NewGuid(), Guid.NewGuid()));

            await _campaigns.InsertAsync(campaign, autoSave: true);
        });

        DateTime? before = null;

        await WithUnitOfWorkAsync(async () =>
        {
            var campaign = await _campaigns.GetAsync(campaignId);
            before = campaign.LastModificationTime ?? campaign.CreationTime;
        });

        // Kökün KENDİ alanlarına dokunmadan yalnızca ilişkiyi değiştiriyoruz.
        await WithUnitOfWorkAsync(async () =>
        {
            var campaign = await _campaigns.GetAsync(campaignId);

            campaign.ProductVariants.Clear();
            campaign.ProductVariants.Add(new CampaignProductVariant(Guid.NewGuid(), Guid.NewGuid()));

            await _campaigns.UpdateAsync(campaign, autoSave: true);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var campaign = await _campaigns.GetAsync(campaignId);
            var after = campaign.LastModificationTime ?? campaign.CreationTime;

            // Bu iddia tutmazsa delta kampanyayı hiç göremez demektir.
            after.ShouldBeGreaterThan(before!.Value);
        });
    }
}
