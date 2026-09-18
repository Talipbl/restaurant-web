using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.BranchBox.Cloud;
using Restaurant.Devices.ChannelHealth;
using Restaurant.Shared.Data;
using Restaurant.Sync.Entities;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;
using Xunit;

namespace Restaurant.BranchBox.Tests;

/// <summary>
/// bkz. REST-330 - kutunun kanal raporları. Entegrasyon testi: katkıcılar arka plan
/// worker'ından çağrılır ve kayıtlar şube filtresine tabidir; kiracı/şube bağlamını kurmayan
/// bir katkıcı sessizce "hiç senkron olmamış" raporlardı.
/// </summary>
public class BranchBoxHeartbeatChannels_Tests : BranchBoxIntegrationTestBase
{
    /// <summary>
    /// Bütün bilinen kanallar raporlanır; REST-331 öncesi rollout/sertifika yetenek sürümü 0 ile
    /// gelir, kutuda hiç aktarım koşusu yoksa aktarım kanalı HİÇ gönderilmez.
    /// </summary>
    [Fact]
    public async Task Collect_Should_Report_Every_Contributed_Channel()
    {
        var snapshot = await CollectAsync();

        snapshot.Channels.Select(x => x.Channel).ShouldBe(new[]
        {
            BranchBoxChannel.Catalog,
            BranchBoxChannel.Identity,
            BranchBoxChannel.Configuration,
            BranchBoxChannel.Definitions,
            BranchBoxChannel.StockCommands,
            BranchBoxChannel.SoftwareRollout,
            BranchBoxChannel.CertificateRotation
        });

        snapshot.Channels.Single(x => x.Channel == BranchBoxChannel.SoftwareRollout).CapabilityVersion.ShouldBe(0);
        snapshot.Channels.Single(x => x.Channel == BranchBoxChannel.CertificateRotation).CapabilityVersion.ShouldBe(0);
        snapshot.Channels.Single(x => x.Channel == BranchBoxChannel.Catalog).CapabilityVersion.ShouldBe(1);
    }

    /// <summary>Feed nesli ve uygulanan sıra buluta gider; bulut hedef sırayla karşılaştırır.</summary>
    [Fact]
    public async Task Catalog_Channel_Should_Carry_Feed_Cursor_And_Masked_Error()
    {
        var generation = Guid.NewGuid();

        await WithBoxScopeAsync(async provider =>
        {
            var state = new CatalogSyncState(Guid.NewGuid(), BranchBoxTestData.OrganizationUnitId)
            {
                TenantId = BranchBoxTestData.TenantId
            };
            state.RecordFeedSuccess(DateTime.UtcNow, generation, 17);
            state.RecordFailure(DateTime.UtcNow, "Bağlantı reddedildi: token=abcdefghijklmnopqrstuvwxyz0123456789");
            await provider.GetRequiredService<IRepository<CatalogSyncState, Guid>>().InsertAsync(state, autoSave: true);
        });

        var catalog = (await CollectAsync()).Channels.Single(x => x.Channel == BranchBoxChannel.Catalog);

        catalog.Generation.ShouldBe(generation);
        catalog.AppliedSequence.ShouldBe(17);
        catalog.ConsecutiveFailureCount.ShouldBe(1);
        catalog.ErrorCode.ShouldBe(BranchBoxChannelErrorCodes.SyncFailed(BranchBoxChannel.Catalog));
        catalog.CorrelationId.ShouldStartWith("bbx-");
        catalog.ErrorSummary.ShouldNotBeNull();
        catalog.ErrorSummary.ShouldNotContain("abcdefghijklmnopqrstuvwxyz");
        catalog.ErrorSummary.ShouldContain("Bağlantı reddedildi");
    }

    /// <summary>Kutunun kendi sırrı hiçbir kanal özetinde buluta gitmez.</summary>
    [Fact]
    public async Task Channel_Error_Should_Not_Leak_Credential()
    {
        const string credential = "kutu-sirri-7Hq";

        await WithBoxScopeAsync(async provider =>
        {
            var state = new IdentitySyncState(Guid.NewGuid(), BranchBoxTestData.OrganizationUnitId)
            {
                TenantId = BranchBoxTestData.TenantId
            };
            state.RecordFailure(DateTime.UtcNow, $"401 for credential {credential}");
            await provider.GetRequiredService<IRepository<IdentitySyncState, Guid>>().InsertAsync(state, autoSave: true);
        });

        var identity = (await CollectAsync(credential)).Channels.Single(x => x.Channel == BranchBoxChannel.Identity);

        identity.ErrorSummary.ShouldNotBeNull();
        identity.ErrorSummary.ShouldNotContain(credential);
    }

    private async Task<BranchBoxHeartbeatSnapshot> CollectAsync(string credential = "sır")
    {
        using var scope = ServiceProvider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IBranchBoxHeartbeatCollector>()
            .CollectAsync(lastCloudError: null, credential: credential);
    }

    private async Task WithBoxScopeAsync(Func<IServiceProvider, Task> action)
    {
        using var scope = ServiceProvider.CreateScope();
        var provider = scope.ServiceProvider;

        using (provider.GetRequiredService<ICurrentTenant>().Change(BranchBoxTestData.TenantId))
        {
            provider.GetRequiredService<ICurrentOrganizationUnit>().Change(BranchBoxTestData.OrganizationUnitId);
            using var uow = provider.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true);
            await action(provider);
            await uow.CompleteAsync();
        }
    }
}
