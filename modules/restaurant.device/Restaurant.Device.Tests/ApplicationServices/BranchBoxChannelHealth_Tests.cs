using Restaurant.Devices.ChannelHealth;
using Restaurant.Devices.Dtos;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Services;
using Restaurant.Shared.Organizations;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Data;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.SettingManagement;
using Volo.Abp.Settings;
using Volo.Abp.Validation;
using Xunit;

namespace Restaurant.Devices.Tests.ApplicationServices;

/// <summary>
/// Heartbeat → kanal projeksiyonu → kiracı/host yüzeyi. Test uygulama
/// katmanında: kimlik kapısı, filtreler ve Mapster eşlemesi ancak uçtan çağrılınca sınanır
/// (Mapster runtime'da derlendiği için yeşil build eşlemeyi kanıtlamaz).
/// </summary>
public class BranchBoxChannelHealth_Tests : DevicesIntegrationTestBase
{
    private readonly IBranchBoxAppService _appService;
    private readonly IHostBranchBoxAppService _hostAppService;
    private readonly IBranchBoxChannelHealthAppService _channelHealthAppService;
    private readonly IHostBranchBoxChannelHealthAppService _hostChannelHealthAppService;
    /// <summary>Kaldırılan görünüm ayarının adı; sahadaki eski satırlar bu adla durur.</summary>
    private const string RemovedChannelHealthSettingName = "Devices.ChannelHealth.Enabled";

    private readonly ISettingRepository _settingRepository;
    private readonly ICurrentTenant _currentTenant;
    private readonly IDataFilter _dataFilter;

    public BranchBoxChannelHealth_Tests()
    {
        _appService = GetRequiredService<IBranchBoxAppService>();
        _hostAppService = GetRequiredService<IHostBranchBoxAppService>();
        _channelHealthAppService = GetRequiredService<IBranchBoxChannelHealthAppService>();
        _hostChannelHealthAppService = GetRequiredService<IHostBranchBoxChannelHealthAppService>();
        _settingRepository = GetRequiredService<ISettingRepository>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
        _dataFilter = GetRequiredService<IDataFilter>();
    }

    /// <summary>
    /// Eski sürüm kutu protokol alanını hiç göndermez. Heartbeat kabul edilir ve düz alanlardan
    /// türetilen kanallar görünür; eski kutunun hiç bildirmediği kanallar TAHMİN edilmez.
    /// </summary>
    [Fact]
    public async Task Legacy_Heartbeat_Should_Project_Known_Channels_And_Leave_Others_Unknown()
    {
        var tenantId = Guid.NewGuid();
        var (boxId, credential) = await CreateEnrolledBoxAsync(tenantId);

        var result = await HeartbeatAsync(tenantId, boxId, credential, dto =>
        {
            dto.CatalogConsecutiveFailureCount = 2;
            dto.DeadLetteredSyncCommandCount = 1;
            dto.PendingSyncCommandCount = 4;
        });
        result.Accepted.ShouldBeTrue();

        var summary = await GetHostSummaryAsync(boxId);

        summary.Channels.Count.ShouldBe(Enum.GetValues<BranchBoxChannel>().Length);
        Channel(summary, BranchBoxChannel.Catalog).State.ShouldBe(BranchBoxChannelState.Failed);
        Channel(summary, BranchBoxChannel.Catalog).ErrorCode
            .ShouldBe(BranchBoxChannelErrorCodes.SyncFailed(BranchBoxChannel.Catalog));
        Channel(summary, BranchBoxChannel.StockCommands).State.ShouldBe(BranchBoxChannelState.Blocked);
        Channel(summary, BranchBoxChannel.StockCommands).PendingCount.ShouldBe(4);
        Channel(summary, BranchBoxChannel.Identity).State.ShouldBe(BranchBoxChannelState.Unknown);
        Channel(summary, BranchBoxChannel.CertificateRotation).State.ShouldBe(BranchBoxChannelState.Unknown);
        summary.WorstState.ShouldBe(BranchBoxChannelState.Blocked);
    }

    [Fact]
    public async Task V2_Heartbeat_Should_Upsert_Idempotently_And_Write_History_Once()
    {
        var tenantId = Guid.NewGuid();
        var (boxId, credential) = await CreateEnrolledBoxAsync(tenantId);

        for (var i = 0; i < 2; i++)
        {
            await HeartbeatAsync(tenantId, boxId, credential, dto => UseChannels(dto,
                Report(BranchBoxChannel.Identity, r =>
                {
                    r.ConsecutiveFailureCount = 1;
                    r.ErrorCode = "BranchBox:Channel:Identity:SyncFailed";
                    r.CorrelationId = "bbx-0011223344556677";
                }),
                Report(BranchBoxChannel.Catalog)));
        }

        var (rows, history) = await ReadProjectionAsync(boxId);

        rows.Count.ShouldBe(2);
        rows.Select(x => x.Channel).Distinct().Count().ShouldBe(2);
        history.Count.ShouldBe(1);
        history[0].Channel.ShouldBe(BranchBoxChannel.Identity);
        history[0].CorrelationId.ShouldBe("bbx-0011223344556677");
    }

    /// <summary>İyileşen kanalın etkin hatası temizlenir, geçmiş korunur.</summary>
    [Fact]
    public async Task Recovery_Should_Clear_Active_Error_And_Keep_History()
    {
        var tenantId = Guid.NewGuid();
        var (boxId, credential) = await CreateEnrolledBoxAsync(tenantId);

        await HeartbeatAsync(tenantId, boxId, credential, dto => UseChannels(dto,
            Report(BranchBoxChannel.Definitions, r => r.ErrorCode = "BranchBox:Channel:Definitions:SyncFailed")));
        await HeartbeatAsync(tenantId, boxId, credential, dto => UseChannels(dto,
            Report(BranchBoxChannel.Definitions)));

        var (rows, history) = await ReadProjectionAsync(boxId);

        rows.Single().ErrorCode.ShouldBeNull();
        rows.Single().ErrorSince.ShouldBeNull();
        history.Count.ShouldBe(2);
        history.OrderBy(x => x.OccurredAt).Last().PreviousErrorCode
            .ShouldBe("BranchBox:Channel:Definitions:SyncFailed");
    }

    /// <summary>
    /// Daha yeni sürüm kutunun bulutun tanımadığı kanalı reddedilmez (heartbeat reddi kutuyu
    /// çevrimdışı gösterirdi); aynı kanal iki kez gelirse sonuncusu geçerlidir.
    /// </summary>
    [Fact]
    public async Task Unknown_Channel_Should_Be_Ignored_And_Duplicate_Should_Take_Last()
    {
        var tenantId = Guid.NewGuid();
        var (boxId, credential) = await CreateEnrolledBoxAsync(tenantId);

        var result = await HeartbeatAsync(tenantId, boxId, credential, dto => UseChannels(dto,
            Report((BranchBoxChannel)99),
            Report(BranchBoxChannel.Catalog, r => r.AppliedSequence = 1),
            Report(BranchBoxChannel.Catalog, r => r.AppliedSequence = 7)));

        result.Accepted.ShouldBeTrue();
        var (rows, _) = await ReadProjectionAsync(boxId);
        rows.Single().Channel.ShouldBe(BranchBoxChannel.Catalog);
        rows.Single().AppliedSequence.ShouldBe(7);
    }

    [Fact]
    public async Task Too_Many_Channels_Should_Be_Rejected_By_Validation()
    {
        var tenantId = Guid.NewGuid();
        var (boxId, credential) = await CreateEnrolledBoxAsync(tenantId);

        await Should.ThrowAsync<AbpValidationException>(() => HeartbeatAsync(tenantId, boxId, credential, dto =>
            UseChannels(dto, Enumerable.Range(0, BranchBoxChannelHealthConsts.MaxChannelCount + 1)
                .Select(_ => Report(BranchBoxChannel.Catalog)).ToArray())));
    }

    [Fact]
    public async Task History_Should_Stay_Bounded_Per_Channel()
    {
        var tenantId = Guid.NewGuid();
        var (boxId, credential) = await CreateEnrolledBoxAsync(tenantId);

        for (var i = 0; i < BranchBoxChannelHealthConsts.MaxHistoryPerChannel + 10; i++)
        {
            var code = "code-" + i;
            await HeartbeatAsync(tenantId, boxId, credential, dto => UseChannels(dto,
                Report(BranchBoxChannel.Catalog, r => r.ErrorCode = code)));
        }

        var (_, history) = await ReadProjectionAsync(boxId);
        history.Count.ShouldBe(BranchBoxChannelHealthConsts.MaxHistoryPerChannel);
        history.ShouldContain(x => x.ErrorCode == "code-" + (BranchBoxChannelHealthConsts.MaxHistoryPerChannel + 9));
    }

    /// <summary>Backfill düz alanlardan doldurur ve TEKRAR çalıştırıldığında hiçbir şey yazmaz.</summary>
    [Fact]
    public async Task Backfill_Should_Fill_From_Legacy_Fields_Once()
    {
        var tenantId = Guid.NewGuid();
        var (boxId, _) = await CreateEnrolledBoxAsync(tenantId);

        // Heartbeat'i projeksiyonu DEĞİL yalnız düz alanları yazan yoldan kaydet: kanal
        // projeksiyonu olmayan eski kayıtlardaki durum budur.
        await WithTenantUowAsync(tenantId, async () =>
            await GetRequiredService<BranchBoxManager>().RecordHeartbeatAsync(
                boxId, "1.0.0", "Windows", 0, 0, null, catalogConsecutiveFailureCount: 1));

        var contributor = GetRequiredService<BranchBoxChannelHealthBackfillContributor>();
        await WithTenantUowAsync(tenantId, () => contributor.SeedAsync(new DataSeedContext(tenantId)));
        var (first, _) = await ReadProjectionAsync(boxId);

        await WithTenantUowAsync(tenantId, () => contributor.SeedAsync(new DataSeedContext(tenantId)));
        var (second, _) = await ReadProjectionAsync(boxId);

        first.Select(x => x.Channel).ShouldBe(
            new[] { BranchBoxChannel.Catalog, BranchBoxChannel.StockCommands }, ignoreOrder: true);
        second.Select(x => x.Id).ShouldBe(first.Select(x => x.Id), ignoreOrder: true);
        first.Single(x => x.Channel == BranchBoxChannel.Catalog).ConsecutiveFailureCount.ShouldBe(1);
    }

    /// <summary>
    /// Kaldırılan görünüm ayarının veritabanında "kapalı" kalmış satırı davranışı etkilemez (AC-29).
    /// Satır ayar yöneticisi değil depo üzerinden yazılır: tanımı kalkan ayar yöneticiden yazılamaz,
    /// sahada ise satır önceki sürümden kalmıştır.
    /// </summary>
    [Fact]
    public async Task Should_Show_Channel_Health_When_Setting_Row_Is_False()
    {
        var tenantId = Guid.NewGuid();
        var (boxId, credential) = await CreateEnrolledBoxAsync(tenantId);
        await HeartbeatAsync(tenantId, boxId, credential, dto => dto.CatalogConsecutiveFailureCount = 1);
        await WithUnitOfWorkAsync(() => _settingRepository.InsertAsync(
            new Setting(
                Guid.NewGuid(),
                RemovedChannelHealthSettingName,
                "false",
                TenantSettingValueProvider.ProviderName,
                tenantId.ToString()),
            autoSave: true));

        using (_currentTenant.Change(tenantId))
        {
            var list = await _channelHealthAppService.GetListAsync(new GetBranchBoxChannelHealthListDto());

            list.IsEnabled.ShouldBeTrue();
            list.Items.Select(x => x.BranchBoxId).ShouldBe(new[] { boxId });
            list.Items.Single().Channels.ShouldNotBeEmpty();

            var history = await _channelHealthAppService.GetHistoryAsync(
                boxId, new GetBranchBoxChannelHealthHistoryDto { Channel = BranchBoxChannel.Catalog });
            history.Items.Single().ErrorCode.ShouldBe(BranchBoxChannelErrorCodes.SyncFailed(BranchBoxChannel.Catalog));
        }

        // Satır gerçekten tabloda: test, satır yokken geçen bir test değil.
        await WithUnitOfWorkAsync(async () =>
            (await _settingRepository.FindAsync(
                RemovedChannelHealthSettingName,
                TenantSettingValueProvider.ProviderName,
                tenantId.ToString()))!.Value.ShouldBe("false"));
    }

    /// <summary>Kiracı yalnız kendi kutularını görür; başkasının kutusunun geçmişi kimlikle okunamaz.</summary>
    [Fact]
    public async Task Tenant_Surface_Should_Not_Cross_Tenant_Boundary()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var (boxA, credentialA) = await CreateEnrolledBoxAsync(tenantA, "A");
        var (boxB, credentialB) = await CreateEnrolledBoxAsync(tenantB, "B");
        await HeartbeatAsync(tenantA, boxA, credentialA);
        await HeartbeatAsync(tenantB, boxB, credentialB, dto => dto.CatalogConsecutiveFailureCount = 1);

        using (_currentTenant.Change(tenantA))
        {
            var list = await _channelHealthAppService.GetListAsync(new GetBranchBoxChannelHealthListDto());

            list.IsEnabled.ShouldBeTrue();
            list.Items.Select(x => x.BranchBoxId).ShouldBe(new[] { boxA });

            await Should.ThrowAsync<EntityNotFoundException>(() =>
                _channelHealthAppService.GetHistoryAsync(boxB, new GetBranchBoxChannelHealthHistoryDto()));

            // Kutu kimliğiyle süzmek de sınırı delmez.
            var filtered = await _channelHealthAppService.GetListAsync(
                new GetBranchBoxChannelHealthListDto { BranchBoxId = boxB });
            filtered.Items.ShouldBeEmpty();
        }
    }

    /// <summary>Şube filtresi: kiracı bütün şubelerini görür, istenirse tek şubeye süzer.</summary>
    [Fact]
    public async Task Tenant_Surface_Should_Filter_By_Organization_Unit()
    {
        var tenantId = Guid.NewGuid();
        var (boxA, credentialA) = await CreateEnrolledBoxAsync(tenantId, "Kadıköy");
        var (boxB, credentialB) = await CreateEnrolledBoxAsync(tenantId, "Beşiktaş");
        await HeartbeatAsync(tenantId, boxA, credentialA);
        await HeartbeatAsync(tenantId, boxB, credentialB);

        using (_currentTenant.Change(tenantId))
        {
            var all = await _channelHealthAppService.GetListAsync(new GetBranchBoxChannelHealthListDto());
            all.Items.Count.ShouldBe(2);

            var ou = all.Items.Single(x => x.BranchBoxId == boxB).OrganizationUnitId;
            var one = await _channelHealthAppService.GetListAsync(
                new GetBranchBoxChannelHealthListDto { OrganizationUnitId = ou });
            one.Items.Select(x => x.BranchBoxId).ShouldBe(new[] { boxB });
        }
    }

    /// <summary>Host bütün kiracıları görür (bayraktan bağımsız) ve kiracıya göre süzebilir.</summary>
    [Fact]
    public async Task Host_Surface_Should_See_All_Tenants_And_Filter_By_Tenant()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var (boxA, credentialA) = await CreateEnrolledBoxAsync(tenantA, "A");
        var (boxB, credentialB) = await CreateEnrolledBoxAsync(tenantB, "B");
        await HeartbeatAsync(tenantA, boxA, credentialA);
        await HeartbeatAsync(tenantB, boxB, credentialB, dto => dto.CatalogConsecutiveFailureCount = 1);

        var all = await _hostChannelHealthAppService.GetListAsync(new GetHostBranchBoxChannelHealthListDto());
        all.IsEnabled.ShouldBeTrue();
        all.Items.Select(x => x.BranchBoxId).ShouldContain(boxA);
        all.Items.Select(x => x.BranchBoxId).ShouldContain(boxB);

        var onlyB = await _hostChannelHealthAppService.GetListAsync(
            new GetHostBranchBoxChannelHealthListDto { TenantId = tenantB });
        onlyB.Items.Select(x => x.BranchBoxId).ShouldBe(new[] { boxB });
        onlyB.Items.Single().TenantId.ShouldBe(tenantB);

        var history = await _hostChannelHealthAppService.GetHistoryAsync(
            boxB, new GetBranchBoxChannelHealthHistoryDto { Channel = BranchBoxChannel.Catalog });
        history.Items.Single().ErrorCode.ShouldBe(BranchBoxChannelErrorCodes.SyncFailed(BranchBoxChannel.Catalog));
    }

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    private async Task<(Guid BoxId, string Credential)> CreateEnrolledBoxAsync(Guid tenantId, string name = "Kutu")
    {
        var boxId = Guid.Empty;
        var credential = string.Empty;

        await WithTenantUowAsync(tenantId, async () =>
        {
            var box = await _hostAppService.CreateAsync(new HostCreateBranchBoxDto
            {
                TenantId = tenantId,
                OrganizationUnitId = Guid.NewGuid(),
                Name = name
            });
            var token = await _hostAppService.IssueEnrollmentTokenAsync(box.Id);
            var enrolled = await _appService.EnrollAsync(new EnrollBranchBoxDto
            {
                BoxId = box.Id,
                EnrollmentToken = token.Secret
            });

            boxId = box.Id;
            credential = enrolled.Credential;
        });

        return (boxId, credential);
    }

    private async Task<BranchBoxHeartbeatResultDto> HeartbeatAsync(
        Guid tenantId,
        Guid boxId,
        string credential,
        Action<BranchBoxHeartbeatDto>? arrange = null)
    {
        var dto = new BranchBoxHeartbeatDto
        {
            BoxId = boxId,
            Credential = credential,
            Version = "1.0.0",
            BoxTime = DateTime.UtcNow
        };
        arrange?.Invoke(dto);

        BranchBoxHeartbeatResultDto result = null!;
        await WithTenantUowAsync(tenantId, async () => result = await _appService.HeartbeatAsync(dto));
        return result;
    }

    private static void UseChannels(BranchBoxHeartbeatDto dto, params BranchBoxChannelReport[] reports)
    {
        dto.ProtocolVersion = BranchBoxChannelHealthConsts.HeartbeatProtocolVersion;
        dto.Channels = reports.ToList();
    }

    private static BranchBoxChannelReport Report(
        BranchBoxChannel channel,
        Action<BranchBoxChannelReport>? arrange = null)
    {
        var report = new BranchBoxChannelReport
        {
            Channel = channel,
            CapabilityVersion = 1,
            LastAttemptAt = DateTime.UtcNow,
            LastSuccessAt = DateTime.UtcNow,
            AgeSeconds = 5
        };
        arrange?.Invoke(report);
        return report;
    }

    private async Task<BranchBoxHealthSummaryDto> GetHostSummaryAsync(Guid boxId)
    {
        var list = await _hostChannelHealthAppService.GetListAsync(
            new GetHostBranchBoxChannelHealthListDto { BranchBoxId = boxId });

        return list.Items.Single();
    }

    private static BranchBoxChannelHealthDto Channel(BranchBoxHealthSummaryDto summary, BranchBoxChannel channel) =>
        summary.Channels.Single(x => x.Channel == channel);

    private async Task<(List<BranchBoxChannelHealth> Rows, List<BranchBoxChannelHealthHistory> History)>
        ReadProjectionAsync(Guid boxId)
    {
        List<BranchBoxChannelHealth> rows = null!;
        List<BranchBoxChannelHealthHistory> history = null!;

        await WithUnitOfWorkAsync(async () =>
        {
            using (_dataFilter.Disable<IMultiTenant>())
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                rows = await GetRequiredService<IRepository<BranchBoxChannelHealth, Guid>>()
                    .GetListAsync(x => x.BranchBoxId == boxId);
                history = await GetRequiredService<IRepository<BranchBoxChannelHealthHistory, Guid>>()
                    .GetListAsync(x => x.BranchBoxId == boxId);
            }
        });

        return (rows, history);
    }

    private async Task WithTenantUowAsync(Guid tenantId, Func<Task> action)
    {
        using (_currentTenant.Change(tenantId))
        {
            await WithUnitOfWorkAsync(action);
        }
    }
}
