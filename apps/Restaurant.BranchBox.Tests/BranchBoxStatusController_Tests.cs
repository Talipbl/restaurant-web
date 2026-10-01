using System;
using System.Threading;
using System.Threading.Tasks;
using Restaurant.BranchBox.Controllers;
using Restaurant.Devices.Enums;
using Restaurant.Devices.Identity;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Outbox;
using Restaurant.Sync.Runtime;
using Shouldly;
using Xunit;

namespace Restaurant.BranchBox.Tests;

public class BranchBoxStatusController_Tests
{
    private class FakeSyncCommandMetricsProvider : ISyncCommandMetricsProvider
    {
        public SyncCommandMetrics Result { get; set; } = new(0, null, 0, null, null);

        public Task<SyncCommandMetrics> GetAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(Result);
        }
    }

    private class FakeCatalogFreshnessProvider : ICatalogFreshnessProvider
    {
        public CatalogFreshnessDto Result { get; set; } = new();

        public Task<CatalogFreshnessDto> GetAsync()
        {
            return Task.FromResult(Result);
        }
    }

    /// <summary>bkz. REST-326 - yapılandırma kanalının tazelik/sürüm bilgisi.</summary>
    private class FakeConfigurationFreshnessProvider : IConfigurationFreshnessProvider
    {
        public ConfigurationFreshnessDto Result { get; set; } = new();

        public Task<ConfigurationFreshnessDto> GetAsync()
        {
            return Task.FromResult(Result);
        }
    }

    private class FakeDefinitionFreshnessProvider : IDefinitionFreshnessProvider
    {
        public DefinitionFreshnessDto Result { get; set; } = new();

        public Task<DefinitionFreshnessDto> GetAsync() => Task.FromResult(Result);
    }

    /// <summary>
    /// bkz. REST-319 - varsayılan olarak aktive edilmiş bir kutuyu taklit eder; aktivasyon
    /// bekleyen hâli <see cref="Identity"/> değiştirilerek kurulur, provizyonlanmamış kutu için
    /// <c>null</c> bırakılır.
    /// </summary>
    private class FakeBranchBoxIdentityStore : IBranchBoxIdentityStore
    {
        public BranchBoxIdentity? Identity { get; set; } = new()
        {
            BoxId = Guid.NewGuid(),
            TenantId = Guid.NewGuid(),
            OrganizationUnitId = Guid.NewGuid(),
            Credential = "credential",
            ProvisionedAt = DateTime.UtcNow
        };

        public Task<BranchBoxIdentity?> ReadAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(Identity);
        }

        public Task SaveAsync(BranchBoxIdentity identity, CancellationToken cancellationToken = default)
        {
            Identity = identity;
            return Task.CompletedTask;
        }

        public Task MarkRevokedAsync(DateTime revokedAt, CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }
    }

    private class FakeBranchBoxClock : IBranchBoxClock
    {
        public BranchBoxClockSnapshot Snapshot { get; set; } = new(
            BranchBoxClockStatus.Healthy,
            DateTime.UtcNow,
            DateTime.UtcNow,
            0,
            0,
            0,
            null);

        public BranchBoxClockSnapshot GetSnapshot() => Snapshot;

        public DateTime Now => Snapshot.BoxTime;

        public void Synchronize(DateTime serverTime, TimeSpan roundTrip) { }
    }

    [Fact]
    public async Task GetStatusAsync_WhenEverythingHealthy_Returns_Online_And_Zero_Pending()
    {
        var now = new DateTime(2026, 9, 9, 12, 0, 0, DateTimeKind.Utc);
        var commandMetricsProvider = new FakeSyncCommandMetricsProvider
        {
            Result = new SyncCommandMetrics(
                PendingCount: 0,
                OldestPendingAgeSeconds: null,
                DeadLetteredCount: 0,
                LastSuccessAt: now.AddMinutes(-5),
                LastError: null)
        };

        var catalogFreshnessProvider = new FakeCatalogFreshnessProvider
        {
            Result = new CatalogFreshnessDto
            {
                HasEverSynced = true,
                LastSuccessAt = now.AddMinutes(-10),
                LastAttemptAt = now.AddMinutes(-10),
                Age = TimeSpan.FromMinutes(10),
                IsStale = false,
                ConsecutiveFailureCount = 0,
                CatalogVersion = now.AddMinutes(-10)
            }
        };

        var clock = new FakeBranchBoxClock
        {
            Snapshot = new BranchBoxClockSnapshot(
                Status: BranchBoxClockStatus.Healthy,
                BoxTime: now,
                LastSynchronizedAt: now.AddMinutes(-1),
                DriftMilliseconds: 10,
                RoundTripMilliseconds: 25,
                BackwardJumpCount: 0,
                LastBackwardJumpAt: null)
        };

        // bkz. REST-326 - yapılandırma kanalı da durum ucunda raporlanıyor.
        var configurationFreshnessProvider = new FakeConfigurationFreshnessProvider
        {
            Result = new ConfigurationFreshnessDto
            {
                HasEverSynced = true,
                LastSuccessAt = now.AddMinutes(-2),
                LastAttemptAt = now.AddMinutes(-2),
                Age = TimeSpan.FromMinutes(2),
                IsStale = false,
                ConsecutiveFailureCount = 0,
                AppliedHash = "abc123",
                ConfigurationVersion = now.AddMinutes(-2)
            }
        };

        var definitionFreshnessProvider = new FakeDefinitionFreshnessProvider
        {
            Result = new DefinitionFreshnessDto
            {
                HasEverSynced = true,
                LastSuccessAt = now.AddMinutes(-3),
                LastAttemptAt = now.AddMinutes(-3),
                Age = TimeSpan.FromMinutes(3),
                IsStale = false,
                AppliedHash = "definitions123",
                DefinitionVersion = now.AddMinutes(-3)
            }
        };

        var controller = new BranchBoxStatusController(
            commandMetricsProvider,
            catalogFreshnessProvider,
            configurationFreshnessProvider,
            definitionFreshnessProvider,
            clock,
            new FakeBranchBoxIdentityStore(),
            new FakeBootstrapProgressProvider());

        var result = await controller.GetStatusAsync();

        result.ShouldNotBeNull();
        result.IsCloudConnected.ShouldBeTrue();

        // bkz. REST-326 - yapılandırma sürümü ve özeti durum ucunda görünür (kabul kriteri 7).
        result.ConfigurationHash.ShouldBe("abc123");
        result.ConfigurationVersion.ShouldBe(now.AddMinutes(-2));
        result.IsConfigurationStale.ShouldBeFalse();
        result.DefinitionHash.ShouldBe("definitions123");
        result.DefinitionVersion.ShouldBe(now.AddMinutes(-3));
        result.IsDefinitionStale.ShouldBeFalse();
        result.PendingCommandCount.ShouldBe(0);
        result.OldestPendingCommandAgeSeconds.ShouldBeNull();
        result.IsCatalogStale.ShouldBeFalse();
        result.CatalogAgeSeconds.ShouldBe(600);
        result.BoxTime.ShouldBe(now);
    }

    [Fact]
    public async Task GetStatusAsync_WhenSyncFailed_Returns_CloudDisconnected_And_Error()
    {
        var now = new DateTime(2026, 9, 9, 12, 0, 0, DateTimeKind.Utc);
        var commandMetricsProvider = new FakeSyncCommandMetricsProvider
        {
            Result = new SyncCommandMetrics(
                PendingCount: 5,
                OldestPendingAgeSeconds: 300,
                DeadLetteredCount: 0,
                LastSuccessAt: now.AddMinutes(-30),
                LastError: "Connection refused: cloud.restaurant.test")
        };

        var catalogFreshnessProvider = new FakeCatalogFreshnessProvider
        {
            Result = new CatalogFreshnessDto
            {
                HasEverSynced = true,
                LastSuccessAt = now.AddHours(-2),
                LastAttemptAt = now.AddMinutes(-1),
                Age = TimeSpan.FromHours(2),
                IsStale = false,
                ConsecutiveFailureCount = 3,
                CatalogVersion = now.AddHours(-2)
            }
        };

        var clock = new FakeBranchBoxClock
        {
            Snapshot = new BranchBoxClockSnapshot(
                Status: BranchBoxClockStatus.Warning,
                BoxTime: now,
                LastSynchronizedAt: now.AddHours(-1),
                DriftMilliseconds: 50,
                RoundTripMilliseconds: 0,
                BackwardJumpCount: 0,
                LastBackwardJumpAt: null)
        };

        // bkz. REST-326 - yapılandırma kanalı da durum ucunda raporlanıyor.
        var configurationFreshnessProvider = new FakeConfigurationFreshnessProvider
        {
            Result = new ConfigurationFreshnessDto
            {
                HasEverSynced = true,
                LastSuccessAt = now.AddMinutes(-2),
                LastAttemptAt = now.AddMinutes(-2),
                Age = TimeSpan.FromMinutes(2),
                IsStale = false,
                ConsecutiveFailureCount = 0,
                AppliedHash = "abc123",
                ConfigurationVersion = now.AddMinutes(-2)
            }
        };

        var controller = new BranchBoxStatusController(
            commandMetricsProvider,
            catalogFreshnessProvider,
            configurationFreshnessProvider,
            new FakeDefinitionFreshnessProvider(),
            clock,
            new FakeBranchBoxIdentityStore(),
            new FakeBootstrapProgressProvider());

        var result = await controller.GetStatusAsync();

        result.ShouldNotBeNull();
        result.IsCloudConnected.ShouldBeFalse();
        result.PendingCommandCount.ShouldBe(5);
        result.OldestPendingCommandAgeSeconds.ShouldBe(300);
        result.LastError.ShouldNotBeNull();
        result.LastError.ShouldContain("Connection refused");
    }

    [Fact]
    public async Task GetStatusAsync_WhenConfigurationSyncFailed_Returns_CloudDisconnected()
    {
        var configuration = new FakeConfigurationFreshnessProvider
        {
            Result = new ConfigurationFreshnessDto
            {
                ConsecutiveFailureCount = 1,
                LastError = "Yapılandırma özeti uyuşmuyor"
            }
        };
        var controller = new BranchBoxStatusController(
            new FakeSyncCommandMetricsProvider(),
            new FakeCatalogFreshnessProvider(),
            configuration,
            new FakeDefinitionFreshnessProvider(),
            new FakeBranchBoxClock(),
            new FakeBranchBoxIdentityStore(),
            new FakeBootstrapProgressProvider());

        var result = await controller.GetStatusAsync();

        result.IsCloudConnected.ShouldBeFalse();
        result.LastError.ShouldBe("Yapılandırma özeti uyuşmuyor");
    }

    /// <summary>
    /// bkz. REST-319 - SPA satış ekranını açmadan önce kutunun yazma otoritesini devralıp
    /// almadığını bilmeli. Provizyonlanmamış kutu da "hazır değil" sayılır: kimlik dosyası
    /// yokken satış ekranı göstermek, kurulumu yarım kalmış bir kutuyu çalışıyormuş gibi
    /// gösterirdi.
    /// </summary>
    [Theory]
    [InlineData(true, false, true)]   // provizyonlu, aktivasyon bekliyor
    [InlineData(true, true, false)]   // provizyonlu ve aktif
    [InlineData(false, false, true)]  // hiç provizyonlanmamış
    public async Task Status_Should_Report_Activation_Pending(
        bool hasIdentity, bool activated, bool expectedPending)
    {
        var identityStore = new FakeBranchBoxIdentityStore();

        identityStore.Identity = hasIdentity
            ? new BranchBoxIdentity
            {
                BoxId = Guid.NewGuid(),
                TenantId = Guid.NewGuid(),
                OrganizationUnitId = Guid.NewGuid(),
                Credential = "credential",
                ProvisionedAt = DateTime.UtcNow,
                ActivationPending = !activated
            }
            : null;

        var controller = new BranchBoxStatusController(
            new FakeSyncCommandMetricsProvider(),
            new FakeCatalogFreshnessProvider(),
            new FakeConfigurationFreshnessProvider(),
            new FakeDefinitionFreshnessProvider(),
            new FakeBranchBoxClock(),
            identityStore,
            new FakeBootstrapProgressProvider());

        var result = await controller.GetStatusAsync();

        result.ActivationPending.ShouldBe(expectedPending);
    }

    /// <summary>
    /// bkz. REST-319 Faz 6 - kurulum ekranı aktarımın ilerlemesini de okuyor. İlerleme koşu
    /// kaydından geliyor; controller testinde veritabanı yok, bu yüzden ikizle veriliyor.
    /// </summary>
    [Fact]
    public async Task Status_Should_Report_Bootstrap_Progress()
    {
        var progress = new FakeBootstrapProgressProvider
        {
            Result = new BootstrapProgressDto
            {
                HasRun = true,
                Status = BootstrapRunStatus.Running,
                AppliedSectionCount = 3,
                AppliedRecordCount = 1200,
                CurrentSectionName = "Orders"
            }
        };

        var controller = new BranchBoxStatusController(
            new FakeSyncCommandMetricsProvider(),
            new FakeCatalogFreshnessProvider(),
            new FakeConfigurationFreshnessProvider(),
            new FakeDefinitionFreshnessProvider(),
            new FakeBranchBoxClock(),
            new FakeBranchBoxIdentityStore(),
            progress);

        var result = await controller.GetStatusAsync();

        result.Bootstrap.HasRun.ShouldBeTrue();
        result.Bootstrap.AppliedSectionCount.ShouldBe(3);
        result.Bootstrap.CurrentSectionName.ShouldBe("Orders");
    }

    private sealed class FakeBootstrapProgressProvider : IBootstrapProgressProvider
    {
        public BootstrapProgressDto Result { get; set; } = new();

        public Task<BootstrapProgressDto> GetAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Result);
    }
}
