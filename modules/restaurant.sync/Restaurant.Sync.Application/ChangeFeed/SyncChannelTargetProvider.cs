using Restaurant.Devices.ChannelHealth;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.ChangeFeed;
using Restaurant.Sync.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Linq;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Settings;

namespace Restaurant.Sync.Application.ChangeFeed;

/// <summary>
/// bkz. REST-330 - Sync kanallarının bulut tarafı hedefleri (<see cref="IBranchBoxChannelTargetProvider"/>).
///
/// <list type="bullet">
/// <item><b>Katalog / kimlik:</b> hedef, şubenin change-feed akışının son sırası ve nesli
/// (<see cref="SyncChangeFeedStream"/>). Akış kiracıda kapalıysa kutu eski zaman damgası yolunu
/// kullanır; sıra karşılaştırması anlamsız olduğu için hedef DÖNDÜRÜLMEZ (kanal kapalı da
/// değildir — çalışır, yalnız sırası yoktur).</item>
/// <item><b>Yapılandırma / tanım:</b> hedef özet, bulut kutuya sunduğu anda projeksiyona
/// yazılır (sunumda zaten hesaplanıyor; burada yeniden hesaplamak her okuma için bütün
/// reçeteleri dışa aktarmak olurdu). Buradan yalnız kanalın kiracıda KAPALI olduğu bildirilir.</item>
/// </list>
///
/// <para>
/// Kutu kaydı hangi kiracıdaysa ayarlar o kiracının bağlamında okunur; akış satırları kiracı
/// ve şube kimliğiyle açıkça süzülür, ambient filtreye güvenilmez (host okuması filtreyi kapatır).
/// </para>
/// </summary>
[ExposeServices(typeof(IBranchBoxChannelTargetProvider), IncludeSelf = true)]
public class SyncChannelTargetProvider : IBranchBoxChannelTargetProvider, ITransientDependency
{
    private readonly IRepository<SyncChangeFeedStream, Guid> _streamRepository;
    private readonly IAsyncQueryableExecuter _asyncExecuter;
    private readonly ISettingProvider _settingProvider;
    private readonly ICurrentTenant _currentTenant;
    private readonly IDataFilter _dataFilter;

    public SyncChannelTargetProvider(
        IRepository<SyncChangeFeedStream, Guid> streamRepository,
        IAsyncQueryableExecuter asyncExecuter,
        ISettingProvider settingProvider,
        ICurrentTenant currentTenant,
        IDataFilter dataFilter)
    {
        _streamRepository = streamRepository;
        _asyncExecuter = asyncExecuter;
        _settingProvider = settingProvider;
        _currentTenant = currentTenant;
        _dataFilter = dataFilter;
    }

    public async Task<IReadOnlyList<BranchBoxChannelTarget>> GetTargetsAsync(
        IReadOnlyCollection<BranchBoxTargetScope> boxes,
        CancellationToken cancellationToken = default)
    {
        var targets = new List<BranchBoxChannelTarget>();

        foreach (var tenantBoxes in boxes.GroupBy(x => x.TenantId))
        {
            var tenantId = tenantBoxes.Key;
            var flags = await GetFlagsAsync(tenantId);
            var streams = await GetStreamsAsync(tenantId, tenantBoxes.Select(x => x.OrganizationUnitId).Distinct().ToList(),
                cancellationToken);

            foreach (var box in tenantBoxes)
            {
                AddFeedTarget(targets, box, BranchBoxChannel.Catalog, SyncChangeFeedChannel.Catalog,
                    flags.CatalogFeed, streams);
                AddFeedTarget(targets, box, BranchBoxChannel.Identity, SyncChangeFeedChannel.Identity,
                    flags.IdentityFeed, streams);

                if (!flags.Configuration)
                {
                    targets.Add(Disabled(box, BranchBoxChannel.Configuration));
                }

                if (!flags.Definitions)
                {
                    targets.Add(Disabled(box, BranchBoxChannel.Definitions));
                }
            }
        }

        return targets;
    }

    private static void AddFeedTarget(
        ICollection<BranchBoxChannelTarget> targets,
        BranchBoxTargetScope box,
        BranchBoxChannel channel,
        SyncChangeFeedChannel feedChannel,
        bool isFeedEnabled,
        IReadOnlyDictionary<(Guid, SyncChangeFeedChannel), SyncChangeFeedStream> streams)
    {
        if (!isFeedEnabled)
        {
            return;
        }

        // Akış satırı henüz yoksa şubeye hiç sinyal yayılmamıştır: hedef sıra 0'dır, ama nesil
        // bilinmediği için yeniden eşitleme kararı verilmez.
        if (!streams.TryGetValue((box.OrganizationUnitId, feedChannel), out var stream))
        {
            targets.Add(new BranchBoxChannelTarget
            {
                BranchBoxId = box.BranchBoxId,
                Channel = channel,
                TargetSequence = 0
            });
            return;
        }

        targets.Add(new BranchBoxChannelTarget
        {
            BranchBoxId = box.BranchBoxId,
            Channel = channel,
            TargetSequence = stream.LastSequence,
            Generation = stream.Generation,
            MinRetainedSequence = stream.MinRetainedSequence
        });
    }

    private async Task<Dictionary<(Guid, SyncChangeFeedChannel), SyncChangeFeedStream>> GetStreamsAsync(
        Guid? tenantId,
        IReadOnlyCollection<Guid> organizationUnitIds,
        CancellationToken cancellationToken)
    {
        using (_dataFilter.Disable<IMultiTenant>())
        using (_dataFilter.Disable<IMultiOrganizationUnit>())
        {
            var query = (await _streamRepository.GetQueryableAsync())
                .Where(x => x.TenantId == tenantId && organizationUnitIds.Contains(x.OrganizationUnitId));
            var streams = await _asyncExecuter.ToListAsync(query, cancellationToken);

            return streams.ToDictionary(x => (x.OrganizationUnitId, x.Channel));
        }
    }

    private async Task<(bool CatalogFeed, bool IdentityFeed, bool Configuration, bool Definitions)> GetFlagsAsync(
        Guid? tenantId)
    {
        using (_currentTenant.Change(tenantId))
        {
            return (
                await _settingProvider.IsTrueAsync(SyncSettings.CatalogChangeFeedEnabled),
                await _settingProvider.IsTrueAsync(SyncSettings.IdentityChangeFeedEnabled),
                await _settingProvider.IsTrueAsync(SyncSettings.ConfigurationSyncEnabled),
                await _settingProvider.IsTrueAsync(SyncSettings.DefinitionSyncEnabled));
        }
    }

    private static BranchBoxChannelTarget Disabled(BranchBoxTargetScope box, BranchBoxChannel channel) =>
        new()
        {
            BranchBoxId = box.BranchBoxId,
            Channel = channel,
            IsDisabled = true
        };
}
