using Restaurant.Devices.Services;
using Restaurant.Shared.Entities;
using Restaurant.Sync.Configuration;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Services;
using Shouldly;
using System;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.FeatureManagement;
using Volo.Abp.MultiTenancy;
using Volo.Abp.SettingManagement;
using Xunit;

namespace Restaurant.Sync.Tests.ConfigurationSync;

/// <summary>
/// Yapılandırma kanalının BULUT ucu. Kabul kriterlerinden bu dilime düşenler:
/// kimlik, kapsam, kiracı/şube izolasyonu, özellik bayrağı, sözleşme sürümü ve "değişmedi"
/// kısayolu.
/// </summary>
public class ConfigurationSyncAppService_Tests : SyncIntegrationTestBase
{
    private const string InScopeSetting = "Inventory.AllowNegativeStock";
    private const string OutOfScopeSetting = "Abp.Mailing.Smtp.Password";

    private readonly IConfigurationSyncAppService _sync;
    private readonly BranchBoxManager _boxManager;
    private readonly ISettingManager _settingManager;
    private readonly IFeatureManager _featureManager;
    private readonly IRepository<BranchSecuritySettings, Guid> _branchSecurityRepository;
    private readonly IRepository<BranchDaySettings, Guid> _branchDayRepository;
    private readonly ICurrentTenant _currentTenant;

    public ConfigurationSyncAppService_Tests()
    {
        _sync = GetRequiredService<IConfigurationSyncAppService>();
        _boxManager = GetRequiredService<BranchBoxManager>();
        _settingManager = GetRequiredService<ISettingManager>();
        _featureManager = GetRequiredService<IFeatureManager>();
        _branchSecurityRepository = GetRequiredService<IRepository<BranchSecuritySettings, Guid>>();
        _branchDayRepository = GetRequiredService<IRepository<BranchDaySettings, Guid>>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    /* ========================================
     * KİMLİK VE SÖZLEŞME
     * ======================================== */

    /// <summary>
    /// Tanınmayan kutu istisna ALMAZ: kutu "ulaşamıyorum" ile "tanınmıyorum" durumlarını ayırt
    /// edebilmeli (katalog/kimlik kanallarıyla aynı sözleşme).
    /// </summary>
    [Fact]
    public async Task Should_Reject_Unknown_Box_Without_Throwing()
    {
        var result = await _sync.GetConfigurationAsync(new ConfigurationSyncRequestDto
        {
            BoxId = Guid.NewGuid(),
            Credential = "yok"
        });

        result.Accepted.ShouldBeFalse();
        result.IsRevoked.ShouldBeFalse();
        result.Settings.ShouldBeEmpty();
    }

    [Fact]
    public async Task Should_Reject_Wrong_Credential()
    {
        var (boxId, _) = await ProvisionBoxAsync(Guid.NewGuid());

        var result = await _sync.GetConfigurationAsync(Request(boxId, "yanlış-sır"));

        result.Accepted.ShouldBeFalse();
        result.Settings.ShouldBeEmpty();
    }

    /// <summary>
    /// Sözleşme uyuşmazlığında snapshot ÜRETİLMEZ ve cevap BULUTUN sürümünü taşır; kutu bunu
    /// kendi sürümüyle karşılaştırıp "ben eskiyim" sonucunu çıkarabilmeli, bunu
    /// "tanınmıyorum"dan ayırabilmelidir.
    /// </summary>
    [Fact]
    public async Task Should_Refuse_An_Unknown_Protocol_Version_And_Report_Its_Own()
    {
        var (boxId, credential) = await ProvisionBoxAsync(Guid.NewGuid());

        var result = await _sync.GetConfigurationAsync(new ConfigurationSyncRequestDto
        {
            BoxId = boxId,
            Credential = credential,
            ProtocolVersion = ConfigurationSyncConsts.ProtocolVersion + 1
        });

        result.Accepted.ShouldBeFalse();
        result.IsRevoked.ShouldBeFalse();
        result.ProtocolVersion.ShouldBe(ConfigurationSyncConsts.ProtocolVersion);
        result.Settings.ShouldBeEmpty();
    }

    /* ========================================
     * ÖZELLİK BAYRAĞI
     * ======================================== */

    /// <summary>
    /// Bayrak varsayılan KAPALI (ana Story'nin 11. kabul kriteri) ve kapalıyken gövde HİÇ
    /// üretilmez: kapalı bir kanalın veri okuması da olmamalı.
    /// </summary>
    [Fact]
    public async Task Channel_Should_Be_Disabled_By_Default_And_Carry_No_Body()
    {
        var branchId = Guid.NewGuid();
        var (boxId, credential) = await ProvisionBoxAsync(branchId);

        await SetSettingAsync(InScopeSetting, "true");

        var result = await _sync.GetConfigurationAsync(Request(boxId, credential));

        result.Accepted.ShouldBeTrue();
        result.IsEnabled.ShouldBeFalse();
        result.Settings.ShouldBeEmpty();
        result.Hash.ShouldBeEmpty();
    }

    /* ========================================
     * KAPSAM
     * ======================================== */

    /// <summary>
    /// Kapsam ön ek listesiyle sınırlıdır: kiracı ayarları arasında sır olabilir (ör. e-posta
    /// parolası) ve çalınan bir kutu onları taşımamalı.
    /// </summary>
    [Fact]
    public async Task Should_Carry_Only_In_Scope_Settings()
    {
        var branchId = Guid.NewGuid();
        var (boxId, credential) = await ProvisionBoxAsync(branchId);

        await EnableChannelAsync();
        await SetSettingAsync(InScopeSetting, "true");
        await SetSettingAsync(OutOfScopeSetting, "çok-gizli");

        var result = await _sync.GetConfigurationAsync(Request(boxId, credential));

        result.IsEnabled.ShouldBeTrue();
        result.Settings.ShouldContain(x => x.Name == InScopeSetting && x.Value == "true");
        result.Settings.ShouldNotContain(x => x.Name == OutOfScopeSetting);
    }

    /// <summary>Şube ayarları kutunun KENDİ şubesinden gelir ve snapshot'a düşer.</summary>
    [Fact]
    public async Task Should_Carry_The_Branch_Policy_Rows()
    {
        var branchId = Guid.NewGuid();
        var (boxId, credential) = await ProvisionBoxAsync(branchId);

        await EnableChannelAsync();
        await WithUnitOfWorkAsync(async () =>
        {
            await _branchSecurityRepository.InsertAsync(
                new BranchSecuritySettings(branchId, 11), autoSave: true);
            await _branchDayRepository.InsertAsync(
                new BranchDaySettings(branchId, 4), autoSave: true);
        });

        var result = await _sync.GetConfigurationAsync(Request(boxId, credential));

        result.BranchSecurity.ShouldNotBeNull();
        result.BranchSecurity!.InactivityLockTimeoutMinutes.ShouldBe(11);
        result.BranchDay.ShouldNotBeNull();
        result.BranchDay!.DayStartHour.ShouldBe(4);
    }

    /// <summary>
    /// Kabul kriteri 6'nın üretici ucu: başka bir şubenin politika satırı bu kutunun
    /// snapshot'ına GİRMEZ. Negatif izolasyon testi.
    /// </summary>
    [Fact]
    public async Task Should_Not_Leak_Another_Branch_Policy_Rows()
    {
        var branchId = Guid.NewGuid();
        var otherBranchId = Guid.NewGuid();
        var (boxId, credential) = await ProvisionBoxAsync(branchId);

        await EnableChannelAsync();
        await WithUnitOfWorkAsync(async () =>
        {
            await _branchDayRepository.InsertAsync(
                new BranchDaySettings(otherBranchId, 9), autoSave: true);
        });

        var result = await _sync.GetConfigurationAsync(Request(boxId, credential));

        // Kutunun kendi şubesinde satır yok; başkasınınki asla ikame edilmez.
        result.BranchDay.ShouldBeNull();
    }

    /* ========================================
     * ÖZET VE "DEĞİŞMEDİ" KISAYOLU
     * ======================================== */

    /// <summary>
    /// Aynı içerik aynı özeti üretir ve bulut gövdeyi doldurmaz. Bu, kanalın idempotentliğinin
    /// taşıma tarafındaki karşılığı: ikinci çağrı hiçbir şey değiştirmez.
    /// </summary>
    [Fact]
    public async Task Should_Skip_The_Body_When_The_Box_Already_Has_The_Same_Hash()
    {
        var branchId = Guid.NewGuid();
        var (boxId, credential) = await ProvisionBoxAsync(branchId);

        await EnableChannelAsync();
        await SetSettingAsync(InScopeSetting, "true");

        var first = await _sync.GetConfigurationAsync(Request(boxId, credential));
        first.Hash.ShouldNotBeNullOrWhiteSpace();
        first.IsUnchanged.ShouldBeFalse();

        var second = await _sync.GetConfigurationAsync(Request(boxId, credential, first.Hash));

        second.IsUnchanged.ShouldBeTrue();
        second.Hash.ShouldBe(first.Hash);
        second.Settings.ShouldBeEmpty();
    }

    /// <summary>
    /// Değer değişince özet de değişir ve gövde yeniden gelir. Bu iddia tutmazsa kutu
    /// değişikliği HİÇ görmez — kanalın var olma sebebi tam da budur.
    /// </summary>
    [Fact]
    public async Task Should_Produce_A_New_Hash_And_Body_When_A_Setting_Changes()
    {
        var branchId = Guid.NewGuid();
        var (boxId, credential) = await ProvisionBoxAsync(branchId);

        await EnableChannelAsync();
        await SetSettingAsync(InScopeSetting, "true");

        var first = await _sync.GetConfigurationAsync(Request(boxId, credential));

        await SetSettingAsync(InScopeSetting, "false");

        var second = await _sync.GetConfigurationAsync(Request(boxId, credential, first.Hash));

        second.IsUnchanged.ShouldBeFalse();
        second.Hash.ShouldNotBe(first.Hash);
        second.Settings.ShouldContain(x => x.Name == InScopeSetting && x.Value == "false");
    }

    /// <summary>
    /// <b>Bu kanalın en kritik iddiası.</b> ABP, bir ayar varsayılan değerine döndürüldüğünde
    /// SATIRI SİLER; zaman damgasına dayalı bir delta bu durumu hiç göremezdi. Ayna modelinde
    /// ise satırın listeden düşmesi özeti değiştirir ve kutu "bu ayar artık yok" sonucunu
    /// çıkarır.
    /// </summary>
    [Fact]
    public async Task Resetting_A_Setting_Should_Change_The_Hash_And_Drop_It_From_The_Body()
    {
        var branchId = Guid.NewGuid();
        var (boxId, credential) = await ProvisionBoxAsync(branchId);

        await EnableChannelAsync();
        await SetSettingAsync(InScopeSetting, "true");

        var withValue = await _sync.GetConfigurationAsync(Request(boxId, credential));
        withValue.Settings.ShouldContain(x => x.Name == InScopeSetting);

        await SetSettingAsync(InScopeSetting, null);

        var afterReset = await _sync.GetConfigurationAsync(Request(boxId, credential, withValue.Hash));

        afterReset.IsUnchanged.ShouldBeFalse();
        afterReset.Hash.ShouldNotBe(withValue.Hash);
        afterReset.Settings.ShouldNotContain(x => x.Name == InScopeSetting);
    }

    /// <summary>Feature değerleri de kanala girer; özete etkileri ayarlarla aynıdır.</summary>
    [Fact]
    public async Task Should_Carry_Tenant_Feature_Values()
    {
        var branchId = Guid.NewGuid();
        var (boxId, credential) = await ProvisionBoxAsync(branchId);

        await EnableChannelAsync();

        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(null))
            {
                await _featureManager.SetAsync(
                    "SettingManagement.Enable",
                    "false",
                    ConfigurationSyncConsts.TenantProviderName,
                    TenantKey(),
                    forceToSet: true);
            }
        });

        var result = await _sync.GetConfigurationAsync(Request(boxId, credential));

        result.Features.ShouldContain(x => x.Name == "SettingManagement.Enable" && x.Value == "false");
    }

    /// <summary>
    /// Sunulan özet kanalın HEDEFİ olarak kaydedilir; kutunun "elimde şu var"
    /// dediği özet bununla karşılaştırılır. Aynı özet tekrar sunulunca satır çoğalmaz.
    /// </summary>
    [Fact]
    public async Task Served_Hash_Should_Be_Recorded_As_Channel_Health_Target()
    {
        var (boxId, credential) = await ProvisionBoxAsync(Guid.NewGuid());
        await EnableChannelAsync();

        var first = await _sync.GetConfigurationAsync(Request(boxId, credential));
        await _sync.GetConfigurationAsync(Request(boxId, credential, first.Hash));

        await WithUnitOfWorkAsync(async () =>
        {
            using (GetRequiredService<Volo.Abp.Data.IDataFilter>()
                       .Disable<Restaurant.Shared.Organizations.IMultiOrganizationUnit>())
            {
                var rows = await GetRequiredService<IRepository<Restaurant.Devices.Entities.BranchBoxChannelHealth, Guid>>()
                    .GetListAsync(x => x.BranchBoxId == boxId);

                var row = rows.ShouldHaveSingleItem();
                row.Channel.ShouldBe(Restaurant.Devices.ChannelHealth.BranchBoxChannel.Configuration);
                row.ServedTargetVersion.ShouldBe(first.Hash);

                // Kutu henüz raporlamadı: hedef bilinir ama kanal Unknown kalır.
                row.ReportedAt.ShouldBeNull();
            }
        });
    }

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    private static ConfigurationSyncRequestDto Request(
        Guid boxId, string credential, string? knownHash = null) =>
        new()
        {
            BoxId = boxId,
            Credential = credential,
            ProtocolVersion = ConfigurationSyncConsts.ProtocolVersion,
            KnownHash = knownHash
        };

    /// <summary>
    /// Test host'u tek kiracıdır ve kutu kaydı <c>TenantId = null</c> ile oluşur; kiracı
    /// sağlayıcı anahtarı da bu yüzden <c>null</c>'dır. Anahtarı tek yerden üretmek, üretici ile
    /// testin aynı satırlara bakmasını garanti eder.
    /// </summary>
    private string? TenantKey() => _currentTenant.Id?.ToString();

    private Task EnableChannelAsync() =>
        SetSettingAsync(SyncSettings.ConfigurationSyncEnabled, "true");

    private async Task SetSettingAsync(string name, string? value)
    {
        await WithUnitOfWorkAsync(async () =>
        {
            await _settingManager.SetAsync(
                name,
                value,
                ConfigurationSyncConsts.TenantProviderName,
                TenantKey(),
                forceToSet: true);
        });
    }

    private async Task<(Guid BoxId, string Credential)> ProvisionBoxAsync(Guid organizationUnitId)
    {
        var boxId = Guid.Empty;
        var credential = string.Empty;

        await WithUnitOfWorkAsync(async () =>
        {
            var box = await _boxManager.CreateAsync(organizationUnitId, $"Kutu {organizationUnitId:N}");
            var token = await _boxManager.IssueEnrollmentTokenAsync(box.Id);
            var (enrolled, secret) = await _boxManager.EnrollAsync(box.Id, token);
            await ActivateBoxForTestAsync(box.Id);

            boxId = enrolled.Id;
            credential = secret;
        });

        return (boxId, credential);
    }
}
