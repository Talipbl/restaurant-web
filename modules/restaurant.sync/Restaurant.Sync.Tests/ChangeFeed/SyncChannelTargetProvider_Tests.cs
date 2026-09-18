using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Restaurant.Devices.ChannelHealth;
using Restaurant.Sync.ChangeFeed;
using Restaurant.Sync.Configuration;
using Restaurant.Sync.Entities;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.SettingManagement;
using Xunit;

namespace Restaurant.Sync.Tests.ChangeFeed;

/// <summary>
/// bkz. REST-330 - kanal hedefi bulutun kendi kaydından gelir; kutu hedef bildirmez.
/// </summary>
public class SyncChannelTargetProvider_Tests : SyncIntegrationTestBase
{
    private readonly IRepository<SyncChangeFeedStream, Guid> _streams;
    private readonly ISettingManager _settingManager;

    public SyncChannelTargetProvider_Tests()
    {
        _streams = GetRequiredService<IRepository<SyncChangeFeedStream, Guid>>();
        _settingManager = GetRequiredService<ISettingManager>();
    }

    /// <summary>
    /// Sağlayıcı arayüz üzerinden kayıtlı olmalı: <c>[ExposeServices]</c> olmadan ABP bu tipi
    /// <c>IBranchBoxChannelTargetProvider</c> olarak kaydetmez ve değerlendirme sessizce hedefsiz kalırdı.
    /// </summary>
    [Fact]
    public void Provider_Should_Be_Registered_Through_The_Device_Contract()
    {
        GetRequiredService<IEnumerable<IBranchBoxChannelTargetProvider>>()
            .ShouldContain(x => x is Restaurant.Sync.Application.ChangeFeed.SyncChannelTargetProvider);
    }

    /// <summary>Bayraklar varsayılan kapalı: feed kanalı hedefsiz, ayna kanallar "kapalı".</summary>
    [Fact]
    public async Task Defaults_Should_Mark_Mirror_Channels_Disabled_And_Give_No_Feed_Target()
    {
        var box = Scope();

        var targets = await GetTargetsAsync(box);

        targets.ShouldNotContain(x => x.Channel == BranchBoxChannel.Catalog);
        targets.ShouldNotContain(x => x.Channel == BranchBoxChannel.Identity);
        targets.Single(x => x.Channel == BranchBoxChannel.Configuration).IsDisabled.ShouldBeTrue();
        targets.Single(x => x.Channel == BranchBoxChannel.Definitions).IsDisabled.ShouldBeTrue();
    }

    [Fact]
    public async Task Enabled_Feed_Should_Target_Stream_Sequence_Generation_And_Retention()
    {
        var box = Scope();
        var generation = Guid.NewGuid();
        await SetAsync(SyncSettings.CatalogChangeFeedEnabled, "true");

        await WithUnitOfWorkAsync(async () =>
        {
            var stream = new SyncChangeFeedStream(Guid.NewGuid(), null, box.OrganizationUnitId,
                SyncChangeFeedChannel.Catalog, generation);
            stream.NextSequence();
            stream.NextSequence();
            stream.NextSequence();
            stream.AdvanceRetention(2);
            await _streams.InsertAsync(stream);
        });

        var target = (await GetTargetsAsync(box)).Single(x => x.Channel == BranchBoxChannel.Catalog);

        target.BranchBoxId.ShouldBe(box.BranchBoxId);
        target.TargetSequence.ShouldBe(3);
        target.Generation.ShouldBe(generation);
        target.MinRetainedSequence.ShouldBe(2);
    }

    /// <summary>Başka şubenin akışı bu kutunun hedefi olamaz.</summary>
    [Fact]
    public async Task Stream_Of_Another_Branch_Should_Not_Leak_Into_Target()
    {
        var box = Scope();
        await SetAsync(SyncSettings.IdentityChangeFeedEnabled, "true");

        await WithUnitOfWorkAsync(async () =>
        {
            var other = new SyncChangeFeedStream(Guid.NewGuid(), null, Guid.NewGuid(),
                SyncChangeFeedChannel.Identity, Guid.NewGuid());
            other.NextSequence();
            await _streams.InsertAsync(other);
        });

        var target = (await GetTargetsAsync(box)).Single(x => x.Channel == BranchBoxChannel.Identity);

        target.TargetSequence.ShouldBe(0);
        target.Generation.ShouldBeNull();
    }

    private static BranchBoxTargetScope Scope() => new(Guid.NewGuid(), null, Guid.NewGuid());

    private async Task<IReadOnlyList<BranchBoxChannelTarget>> GetTargetsAsync(BranchBoxTargetScope box)
    {
        IReadOnlyList<BranchBoxChannelTarget> targets = null!;
        await WithUnitOfWorkAsync(async () =>
            targets = await GetRequiredService<Restaurant.Sync.Application.ChangeFeed.SyncChannelTargetProvider>()
                .GetTargetsAsync(new[] { box }));
        return targets;
    }

    private Task SetAsync(string name, string value) =>
        WithUnitOfWorkAsync(() => _settingManager.SetAsync(
            name, value, ConfigurationSyncConsts.TenantProviderName, null, forceToSet: true));
}
