using System;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Restaurant.Devices.Entities;
using Restaurant.Sync.ChangeFeed;
using Restaurant.Sync.Entities;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Timing;

namespace Restaurant.Sync.Application.ChangeFeed;

/// <summary>
/// Mevcut tenant verisi için payload üretmeden bir tam-snapshot sınırı oluşturur. Kimlik
/// deterministik olduğu için migration/seed tekrarları ikinci bir sinyal yazmaz.
/// </summary>
public class SyncChangeFeedBackfillContributor : IDataSeedContributor, ITransientDependency
{
    private readonly IRepository<BranchBox, Guid> _boxes;
    private readonly IRepository<SyncChangeOutbox, Guid> _outboxes;
    private readonly IClock _clock;

    public SyncChangeFeedBackfillContributor(
        IRepository<BranchBox, Guid> boxes,
        IRepository<SyncChangeOutbox, Guid> outboxes,
        IClock clock)
    {
        _boxes = boxes;
        _outboxes = outboxes;
        _clock = clock;
    }

    public async Task SeedAsync(DataSeedContext context)
    {
        if (!context.TenantId.HasValue ||
            !await (await _boxes.GetQueryableAsync()).AnyAsync())
        {
            return;
        }

        foreach (var channel in Enum.GetValues<SyncChangeFeedChannel>())
        {
            var id = CreateDeterministicId(context.TenantId.Value, channel);
            if (await _outboxes.FindAsync(id) != null)
            {
                continue;
            }

            await _outboxes.InsertAsync(new SyncChangeOutbox(
                id, context.TenantId, channel, SyncChangeFeedProjectionKinds.Baseline,
                Guid.Empty, SyncChangeFeedOperation.ResetRequired, _clock.Now), autoSave: false);
        }
    }

    internal static Guid CreateDeterministicId(Guid tenantId, SyncChangeFeedChannel channel)
    {
        var source = Encoding.UTF8.GetBytes(
            $"restaurant.sync.change-feed.backfill.v1:{tenantId:D}:{(int)channel}");
        var bytes = SHA256.HashData(source)[..16];

        // RFC 4122 variant/version bitleri, kimliği loglarda sıradan rastgele Guid ile aynı
        // biçimde okunabilir tutar; deterministik olma özelliğini değiştirmez.
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x50);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes);
    }
}
