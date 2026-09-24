using Microsoft.Extensions.DependencyInjection;
using Restaurant.Devices.Identity;
using Restaurant.Shared.Entities;
using Restaurant.Sync.Configuration;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Runtime;
using Restaurant.Sync.Tests.Bootstrap;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.SettingManagement;
using Xunit;

namespace Restaurant.Sync.Tests.ConfigurationSync;

/// <summary>
/// bkz. REST-326 - yapılandırma kanalının KUTU ucu: ayna semantiği, idempotentlik, watermark
/// disiplini ve hata yolunda elde kalan yapılandırmanın korunması.
/// </summary>
public class ConfigurationSyncService_Tests : SyncIntegrationTestBase
{
    private const string ManagedSetting = "Inventory.AllowNegativeStock";
    private const string OtherManagedSetting = "Order.LongOpenOrderThresholdMinutes";
    private const string UnmanagedSetting = "Abp.Localization.DefaultLanguage";

    private readonly ConfigurationSyncService _service;
    private readonly FakeConfigurationSyncClient _client;
    private readonly FakeBranchBoxIdentityStore _identityStore;
    private readonly ISettingManager _settingManager;
    private readonly IRepository<ConfigurationSyncState, Guid> _stateRepository;
    private readonly IRepository<BranchSecuritySettings, Guid> _branchSecurityRepository;
    private readonly IRepository<BranchDaySettings, Guid> _branchDayRepository;
    private readonly ICurrentTenant _currentTenant;

    public ConfigurationSyncService_Tests()
    {
        _service = GetRequiredService<ConfigurationSyncService>();
        _client = GetRequiredService<FakeConfigurationSyncClient>();
        _identityStore = GetRequiredService<FakeBranchBoxIdentityStore>();
        _settingManager = GetRequiredService<ISettingManager>();
        _stateRepository = GetRequiredService<IRepository<ConfigurationSyncState, Guid>>();
        _branchSecurityRepository = GetRequiredService<IRepository<BranchSecuritySettings, Guid>>();
        _branchDayRepository = GetRequiredService<IRepository<BranchDaySettings, Guid>>();
        _currentTenant = GetRequiredService<ICurrentTenant>();

        _client.Reset();
        _identityStore.Provision(Guid.NewGuid(), SyncTestData.BranchId, activationPending: false);
    }

    /* ========================================
     * AYNA SEMANTİĞİ
     * ======================================== */

    /// <summary>
    /// Kanalın var olma sebebi: bulutta değişen bir ayar, kutu yeniden bootstrap EDİLMEDEN
    /// yerele iner (kabul kriteri 1).
    /// </summary>
    [Fact]
    public async Task Should_Apply_A_Setting_Without_Re_Bootstrapping()
    {
        _client.Enqueue(FakeConfigurationSyncClient.Snapshot(
            DateTime.UtcNow,
            settings: new List<ConfigurationSettingDto>
            {
                new() { Name = ManagedSetting, Value = "true" }
            }));

        var result = await _service.RunOnceAsync();

        result.IsSuccess.ShouldBeTrue();
        (await ReadSettingAsync(ManagedSetting)).ShouldBe("true");
    }

    /// <summary>
    /// <b>Kanalın en kritik iddiası.</b> Snapshot'ta OLMAYAN kapsam içi ayar kutudan SİLİNİR.
    /// Bu, tombstone taşımadan doğru sonucu veren mekanizmadır: ABP bir ayarı varsayılana
    /// döndürünce satırı siliyor, yani taşınacak bir "silindi" olayı hiç oluşmuyor.
    /// </summary>
    [Fact]
    public async Task Should_Remove_A_Managed_Setting_That_Is_Absent_From_The_Snapshot()
    {
        await SetLocalSettingAsync(ManagedSetting, "true");
        (await ReadSettingAsync(ManagedSetting)).ShouldBe("true");

        _client.Enqueue(FakeConfigurationSyncClient.Snapshot(
            DateTime.UtcNow,
            settings: new List<ConfigurationSettingDto>
            {
                new() { Name = OtherManagedSetting, Value = "90" }
            }));

        var result = await _service.RunOnceAsync();

        result.IsSuccess.ShouldBeTrue();
        (await ReadSettingAsync(ManagedSetting)).ShouldBeNull();
        (await ReadSettingAsync(OtherManagedSetting)).ShouldBe("90");
    }

    /// <summary>
    /// Kapsam DIŞI ayara dokunulmaz. Kanalın taşımadığı bir ayarı silmek, taşımadığı bir ayarı
    /// yazmak kadar yanlıştır — kutunun yerel kurulumuna ait satırlar böyle korunur.
    /// </summary>
    [Fact]
    public async Task Should_Not_Touch_Settings_Outside_The_Channel_Scope()
    {
        await SetLocalSettingAsync(UnmanagedSetting, "tr");

        _client.Enqueue(FakeConfigurationSyncClient.Snapshot(DateTime.UtcNow));

        await _service.RunOnceAsync();

        (await ReadSettingAsync(UnmanagedSetting)).ShouldBe("tr");
    }

    /// <summary>Şube politika satırları da aynalanır: yoksa oluşturulur, farklıysa güncellenir.</summary>
    [Fact]
    public async Task Should_Mirror_The_Branch_Policy_Rows()
    {
        _client.Enqueue(FakeConfigurationSyncClient.Snapshot(
            DateTime.UtcNow,
            branchSecurity: new ConfigurationBranchSecurityDto { InactivityLockTimeoutMinutes = 9 },
            branchDay: new ConfigurationBranchDayDto { DayStartHour = 3 }));

        await _service.RunOnceAsync();

        await WithUnitOfWorkAsync(async () =>
        {
            (await _branchSecurityRepository.GetAsync(SyncTestData.BranchId))
                .InactivityLockTimeoutMinutes.ShouldBe(9);
            (await _branchDayRepository.GetAsync(SyncTestData.BranchId))
                .DayStartHour.ShouldBe(3);
        });
    }

    /// <summary>
    /// Bulutta satır YOKSA kutudaki satır silinir ve şube varsayılana döner. Ayna semantiğinin
    /// şube politikalarındaki karşılığı budur.
    /// </summary>
    [Fact]
    public async Task Should_Delete_A_Branch_Policy_Row_That_Is_Absent_From_The_Snapshot()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            await _branchDayRepository.InsertAsync(
                new BranchDaySettings(SyncTestData.BranchId, 8), autoSave: true);
        });

        _client.Enqueue(FakeConfigurationSyncClient.Snapshot(DateTime.UtcNow, branchDay: null));

        await _service.RunOnceAsync();

        await WithUnitOfWorkAsync(async () =>
        {
            (await _branchDayRepository.FindAsync(SyncTestData.BranchId)).ShouldBeNull();
        });
    }

    /* ========================================
     * IDEMPOTENTLİK VE WATERMARK
     * ======================================== */

    /// <summary>
    /// Kabul kriteri 3: aynı paket birden çok kez gönderilse de yalnız bir kez etkilidir.
    /// İkinci turda kutu elindeki özeti gönderir, bulut gövdeyi doldurmaz ve uygulanacak bir
    /// şey kalmaz.
    /// </summary>
    [Fact]
    public async Task Applying_The_Same_Snapshot_Twice_Should_Be_A_No_Op()
    {
        var snapshot = FakeConfigurationSyncClient.Snapshot(
            DateTime.UtcNow,
            settings: new List<ConfigurationSettingDto>
            {
                new() { Name = ManagedSetting, Value = "true" }
            });

        _client.Enqueue(snapshot);
        var first = await _service.RunOnceAsync();
        first.AppliedRecordCount.ShouldBeGreaterThan(0);

        // Bulut aynı özeti görürse gövdeyi doldurmaz; ikizde bunu elle taklit ediyoruz.
        var unchanged = FakeConfigurationSyncClient.Snapshot(DateTime.UtcNow.AddMinutes(1));
        unchanged.Hash = snapshot.Hash;
        unchanged.IsUnchanged = true;
        _client.Enqueue(unchanged);

        var second = await _service.RunOnceAsync();

        second.IsSuccess.ShouldBeTrue();
        second.IsUnchanged.ShouldBeTrue();
        second.AppliedRecordCount.ShouldBe(0);
        (await ReadSettingAsync(ManagedSetting)).ShouldBe("true");

        // Kutu bir sonraki turda uyguladığı özeti gönderiyor olmalı; göndermezse bulut her
        // turda tam gövde üretir ve "değişmedi" kısayolu hiç çalışmaz.
        _client.LastKnownHash.ShouldBe(snapshot.Hash);
    }

    /// <summary>
    /// Kabul kriteri 9'un çekirdeği: uygulama başarısız olursa watermark İLERLEMEZ. Burada
    /// bozuk bir özetle tetikliyoruz — kutu uyguladığını yerelde yeniden hesaplayıp
    /// karşılaştırıyor ve tutmazsa kendini güncel saymıyor.
    /// </summary>
    [Fact]
    public async Task Should_Not_Advance_The_Watermark_When_The_Hash_Does_Not_Match()
    {
        var snapshot = FakeConfigurationSyncClient.Snapshot(
            DateTime.UtcNow,
            settings: new List<ConfigurationSettingDto>
            {
                new() { Name = ManagedSetting, Value = "true" }
            });

        snapshot.Hash = "bozuk-özet";
        _client.Enqueue(snapshot);

        var result = await _service.RunOnceAsync();

        result.IsSuccess.ShouldBeFalse();

        var state = await ReadStateAsync();
        state.ShouldNotBeNull();
        state!.AppliedHash.ShouldBeNull();
        state.LastSyncedVersion.ShouldBeNull();
        state.ConsecutiveFailureCount.ShouldBeGreaterThan(0);
    }

    /// <summary>
    /// Bulut erişilemezken kutu elindeki yapılandırmayla çalışmaya devam eder ve watermark'a
    /// dokunulmaz: çevrimdışı olmak bozuk olmak değildir.
    /// </summary>
    [Fact]
    public async Task Should_Keep_The_Applied_Configuration_When_The_Cloud_Is_Unreachable()
    {
        _client.Enqueue(FakeConfigurationSyncClient.Snapshot(
            DateTime.UtcNow,
            settings: new List<ConfigurationSettingDto>
            {
                new() { Name = ManagedSetting, Value = "true" }
            }));

        await _service.RunOnceAsync();
        var appliedHash = (await ReadStateAsync())!.AppliedHash;

        _client.FailNextFetch = true;
        var result = await _service.RunOnceAsync();

        result.IsSuccess.ShouldBeFalse();
        (await ReadSettingAsync(ManagedSetting)).ShouldBe("true");
        (await ReadStateAsync())!.AppliedHash.ShouldBe(appliedHash);
    }

    /// <summary>
    /// Sürüm GERİYE gitmez. Bulutun saati sıçrasa bile kutu elindekinden eski bir snapshot'a
    /// dönmemelidir; dönseydi aynı yapılandırma sonsuza dek yeniden uygulanırdı.
    /// </summary>
    [Fact]
    public async Task Should_Refuse_A_Snapshot_Older_Than_The_Applied_One()
    {
        var now = DateTime.UtcNow;

        _client.Enqueue(FakeConfigurationSyncClient.Snapshot(
            now,
            settings: new List<ConfigurationSettingDto>
            {
                new() { Name = ManagedSetting, Value = "true" }
            }));

        await _service.RunOnceAsync();

        _client.Enqueue(FakeConfigurationSyncClient.Snapshot(
            now.AddHours(-1),
            settings: new List<ConfigurationSettingDto>
            {
                new() { Name = ManagedSetting, Value = "false" }
            }));

        var result = await _service.RunOnceAsync();

        result.IsSuccess.ShouldBeFalse();
        (await ReadStateAsync())!.LastSyncedVersion!.Value.ShouldBe(now);
    }

    /* ========================================
     * KANAL KAPALI VE SÖZLEŞME
     * ======================================== */

    /// <summary>
    /// Kanal kapalıyken hiçbir şey uygulanmaz ve bu bir HATA DEĞİLDİR: bayrak varsayılan kapalı
    /// geldiği için hata sayılsaydı her kutu açılışta "arızalı" görünürdü.
    /// </summary>
    [Fact]
    public async Task Disabled_Channel_Should_Not_Count_As_A_Failure()
    {
        await SetLocalSettingAsync(ManagedSetting, "true");

        _client.Enqueue(new ConfigurationSnapshotDto
        {
            Accepted = true,
            IsEnabled = false,
            ProtocolVersion = ConfigurationSyncConsts.ProtocolVersion,
            ServerTime = DateTime.UtcNow,
            Version = DateTime.UtcNow
        });

        var result = await _service.RunOnceAsync();

        result.IsSuccess.ShouldBeTrue();
        result.IsDisabled.ShouldBeTrue();
        (await ReadSettingAsync(ManagedSetting)).ShouldBe("true");
        (await ReadStateAsync())?.ConsecutiveFailureCount.ShouldBe(0);
    }

    /// <summary>
    /// bkz. REST-331 - aktivasyondan ÖNCE kutu Active değildir ve bu ucu çağırınca "Kutu tanınmadı"
    /// alır (hata sayacı artar). Kutu Active olunca kanal kiracıda kapalı çıkıyorsa birikmiş hata
    /// temizlenmeli; yoksa kapalı kanal bulutta ve kutuda sonsuza dek "arızalı" kalır.
    /// Temizlik başarı DEĞİLDİR: uygulanmış yapılandırma olmadığı için LastSuccessAt boş kalır.
    /// </summary>
    [Fact]
    public async Task Disabled_Channel_Should_Clear_Failures_Accumulated_Before_Activation()
    {
        _client.Enqueue(new ConfigurationSnapshotDto
        {
            Accepted = false,
            ProtocolVersion = ConfigurationSyncConsts.ProtocolVersion,
            ServerTime = DateTime.UtcNow
        });

        (await _service.RunOnceAsync()).IsSuccess.ShouldBeFalse();
        (await ReadStateAsync())!.ConsecutiveFailureCount.ShouldBe(1);

        _client.Enqueue(new ConfigurationSnapshotDto
        {
            Accepted = true,
            IsEnabled = false,
            ProtocolVersion = ConfigurationSyncConsts.ProtocolVersion,
            ServerTime = DateTime.UtcNow,
            Version = DateTime.UtcNow
        });

        (await _service.RunOnceAsync()).IsDisabled.ShouldBeTrue();

        var state = await ReadStateAsync();
        state.ShouldNotBeNull();
        state!.ConsecutiveFailureCount.ShouldBe(0);
        state.LastError.ShouldBeNull();
        state.LastSuccessAt.ShouldBeNull();
    }

    /// <summary>
    /// Sözleşme uyuşmazlığı "tanınmıyorum"dan AYIRT EDİLİR: birincisi kutunun yazılımının
    /// eskidiğini söyler ve çözümü güncellemedir.
    /// </summary>
    [Fact]
    public async Task Protocol_Mismatch_Should_Be_Distinguishable_From_An_Unknown_Box()
    {
        _client.Enqueue(new ConfigurationSnapshotDto
        {
            Accepted = false,
            IsRevoked = false,
            ProtocolVersion = ConfigurationSyncConsts.ProtocolVersion + 5,
            ServerTime = DateTime.UtcNow
        });

        var result = await _service.RunOnceAsync();

        result.IsSuccess.ShouldBeFalse();
        result.IsProtocolMismatch.ShouldBeTrue();
        result.IsRevoked.ShouldBeFalse();
    }

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    private async Task<string?> ReadSettingAsync(string name)
    {
        string? value = null;

        await WithUnitOfWorkAsync(async () =>
        {
            value = await _settingManager.GetOrNullAsync(
                name,
                ConfigurationSyncConsts.TenantProviderName,
                _currentTenant.Id?.ToString(),
                fallback: false);
        });

        return value;
    }

    private async Task SetLocalSettingAsync(string name, string? value)
    {
        await WithUnitOfWorkAsync(async () =>
        {
            await _settingManager.SetAsync(
                name,
                value,
                ConfigurationSyncConsts.TenantProviderName,
                _currentTenant.Id?.ToString(),
                forceToSet: true);
        });
    }

    private async Task<ConfigurationSyncState?> ReadStateAsync()
    {
        ConfigurationSyncState? state = null;

        await WithUnitOfWorkAsync(async () =>
        {
            var query = await _stateRepository.GetQueryableAsync();
            state = query.FirstOrDefault(x => x.OrganizationUnitId == SyncTestData.BranchId);
        });

        return state;
    }
}
