using Microsoft.Extensions.Options;
using Restaurant.BranchBox.Cloud;
using Restaurant.Devices.Dtos;
using Restaurant.Devices.Identity;
using Restaurant.Devices.Enums;
using Restaurant.Sync.Outbox;
using Shouldly;
using Xunit;

namespace Restaurant.BranchBox.Tests;

public sealed class BranchBoxCloudAgent_Tests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "restaurant-branchbox-agent-tests",
        Guid.NewGuid().ToString("N"));

    [Fact]
    public void Cloud_Agent_Should_Be_Disabled_By_Default()
    {
        new BranchBoxCloudAgentOptions().Enabled.ShouldBeFalse();
    }

    [Fact]
    public async Task First_Run_Should_Enroll_Delete_Token_And_Send_Heartbeat()
    {
        const string token = "sentinel-token";
        const string credential = "sentinel-credential";
        var fixture = CreateFixture(credential);
        Directory.CreateDirectory(fixture.Paths.IdentityDirectory);
        await File.WriteAllTextAsync(fixture.Paths.EnrollmentTokenPath, token);

        var result = await fixture.Agent.RunOnceAsync();

        result.Status.ShouldBe(BranchBoxCloudRunStatus.Success);
        fixture.Client.EnrollmentRequest!.EnrollmentToken.ShouldBe(token);
        fixture.Client.HeartbeatRequest!.Credential.ShouldBe(credential);
        fixture.Client.HeartbeatRequest.QueueDepth.ShouldBe(7);
        fixture.Client.HeartbeatRequest.CatalogAgeSeconds.ShouldBe(90);
        fixture.Client.HeartbeatRequest.IsCatalogStale.ShouldBeTrue();
        fixture.Client.HeartbeatRequest.PendingSyncCommandCount.ShouldBe(11);
        fixture.Client.HeartbeatRequest.OldestPendingSyncCommandAgeSeconds.ShouldBe(120);
        fixture.Client.HeartbeatRequest.DeadLetteredSyncCommandCount.ShouldBe(2);
        fixture.Client.HeartbeatRequest.LastCommandSyncSuccessAt.ShouldNotBeNull();
        fixture.Client.HeartbeatRequest.ClockStatus.ShouldBe(BranchBoxClockStatus.Warning);
        fixture.Client.HeartbeatRequest.TerminalClockWarningCount.ShouldBe(1);
        fixture.Clock.SynchronizedAt.ShouldBe(fixture.Client.HeartbeatResult.ServerTime);
        fixture.Store.Identity!.Credential.ShouldBe(credential);
        File.Exists(fixture.Paths.EnrollmentTokenPath).ShouldBeFalse();

        // bkz. REST-319 - bulut Active döndüyse yazma otoritesi kutuya geçmiştir.
        fixture.Store.Identity.ActivationPending.ShouldBeFalse();
    }

    /// <summary>
    /// bkz. REST-319 - bulut <c>Enrolled</c> döndüğünde kutu kimliğini SAKLAR ama kendini satışa
    /// hazır saymaz. Enrollment cevabını "artık satabilirim" diye okumak, başlangıç aktarımı
    /// bitmeden şubeyi açardı.
    /// </summary>
    [Fact]
    public async Task Enrollment_Without_Activation_Should_Persist_Identity_As_Pending()
    {
        var fixture = CreateFixture("credential", enrollmentStatus: BranchBoxStatus.Enrolled);
        Directory.CreateDirectory(fixture.Paths.IdentityDirectory);
        await File.WriteAllTextAsync(fixture.Paths.EnrollmentTokenPath, "token");

        var result = await fixture.Agent.RunOnceAsync();

        result.Status.ShouldBe(BranchBoxCloudRunStatus.Success);

        // Kimlik kalıcıdır: kutu buluta bağlanabilmeli ki paketini indirebilsin.
        fixture.Store.Identity!.Credential.ShouldBe("credential");
        fixture.Store.Identity.ActivationPending.ShouldBeTrue();
    }

    /// <summary>
    /// Kabul kriteri: kutu ikinci açılışta TEKRAR KAYDOLMAZ. Yerelde kimlik varken yeniden enroll
    /// etmek tek kullanımlık token'ı boşuna harcar ve buluttaki credential'ı döndürerek kutuyu
    /// elindeki eski sırla baş başa bırakır. Kurulumdan artakalmış bir token dosyası bu kararı
    /// değiştirmemeli - kalıcı kimlik kazanır, dosya yalnızca temizlenir.
    /// </summary>
    [Fact]
    public async Task Second_Run_With_Persisted_Identity_Should_Not_Enroll_Again()
    {
        var fixture = CreateFixture("credential");
        fixture.Store.Identity = CreatePersistedIdentity(fixture);
        Directory.CreateDirectory(fixture.Paths.IdentityDirectory);
        await File.WriteAllTextAsync(fixture.Paths.EnrollmentTokenPath, "artakalan-token");

        var result = await fixture.Agent.RunOnceAsync();

        result.Status.ShouldBe(BranchBoxCloudRunStatus.Success);
        fixture.Client.EnrollmentRequest.ShouldBeNull();
        fixture.Client.HeartbeatRequest!.Credential.ShouldBe("credential");
        File.Exists(fixture.Paths.EnrollmentTokenPath).ShouldBeFalse();
    }

    [Fact]
    public async Task Enrollment_Scope_Mismatch_Should_Not_Persist_Credential()
    {
        var fixture = CreateFixture("credential", organizationUnitId: Guid.NewGuid());
        Directory.CreateDirectory(fixture.Paths.IdentityDirectory);
        await File.WriteAllTextAsync(fixture.Paths.EnrollmentTokenPath, "token");

        var result = await fixture.Agent.RunOnceAsync();

        result.Status.ShouldBe(BranchBoxCloudRunStatus.ReprovisionRequired);
        fixture.Store.Identity.ShouldBeNull();
        File.Exists(fixture.Paths.ReprovisionRequiredPath).ShouldBeTrue();
    }

    [Fact]
    public async Task Revoked_Heartbeat_Should_Persist_Revoke_State()
    {
        var fixture = CreateFixture("credential");
        fixture.Store.Identity = new BranchBoxIdentity
        {
            BoxId = fixture.BoxId,
            TenantId = fixture.TenantId,
            OrganizationUnitId = fixture.OrganizationUnitId,
            Credential = "credential",
            ProvisionedAt = DateTime.UtcNow
        };
        fixture.Client.HeartbeatResult = new BranchBoxHeartbeatResultDto
        {
            Accepted = false,
            IsRevoked = true
        };

        var result = await fixture.Agent.RunOnceAsync();

        result.Status.ShouldBe(BranchBoxCloudRunStatus.Revoked);
        fixture.Store.Identity!.IsRevoked.ShouldBeTrue();
    }

    /// <summary>
    /// bkz. REST-319 Faz 6 - aktivasyon bulutta yapılır; kutu onu heartbeat'ten öğrenir ve
    /// kalıcı kimlik dosyasına YAZAR. Yalnız bellekte tutulsaydı kutu her yeniden başlatmada
    /// kendini "aktarım bekliyor" sayar ve satış bir sonraki heartbeat'e kadar kapalı kalırdı.
    /// </summary>
    [Fact]
    public async Task Heartbeat_Reporting_Active_Should_Clear_Pending_Activation()
    {
        var fixture = CreateFixture("credential");
        fixture.Store.Identity = CreatePendingIdentity(fixture);
        fixture.Client.HeartbeatResult = new BranchBoxHeartbeatResultDto
        {
            Accepted = true,
            ServerTime = DateTime.UtcNow,
            Status = BranchBoxStatus.Active
        };

        var result = await fixture.Agent.RunOnceAsync();

        result.Status.ShouldBe(BranchBoxCloudRunStatus.Success);
        fixture.Store.Identity!.ActivationPending.ShouldBeFalse();
        fixture.Store.Identity.Credential.ShouldBe("credential");
    }

    /// <summary>
    /// Kutu henüz aktive edilmediyse bayrak KORUNUR: aktarım bitmeden satış açılmamalı.
    /// </summary>
    [Fact]
    public async Task Heartbeat_Reporting_Enrolled_Should_Keep_Pending_Activation()
    {
        var fixture = CreateFixture("credential");
        fixture.Store.Identity = CreatePendingIdentity(fixture);
        fixture.Client.HeartbeatResult = new BranchBoxHeartbeatResultDto
        {
            Accepted = true,
            ServerTime = DateTime.UtcNow,
            Status = BranchBoxStatus.Enrolled
        };

        await fixture.Agent.RunOnceAsync();

        fixture.Store.Identity!.ActivationPending.ShouldBeTrue();
    }

    [Fact]
    public async Task Network_Failure_Should_Be_Transient_And_Must_Not_Revoke()
    {
        var fixture = CreateFixture("credential");
        fixture.Store.Identity = CreatePersistedIdentity(fixture);
        fixture.Client.HeartbeatException = new HttpRequestException("network down");

        var result = await fixture.Agent.RunOnceAsync();

        result.Status.ShouldBe(BranchBoxCloudRunStatus.TransientFailure);
        fixture.Store.Identity!.IsRevoked.ShouldBeFalse();
    }

    [Fact]
    public async Task Non_Revoked_Rejection_Should_Not_Start_Enrollment_Or_Revoke()
    {
        var fixture = CreateFixture("credential");
        fixture.Store.Identity = CreatePersistedIdentity(fixture);
        fixture.Client.HeartbeatResult = new BranchBoxHeartbeatResultDto
        {
            Accepted = false,
            IsRevoked = false
        };

        var result = await fixture.Agent.RunOnceAsync();

        result.Status.ShouldBe(BranchBoxCloudRunStatus.Rejected);
        fixture.Client.EnrollmentRequest.ShouldBeNull();
        fixture.Store.Identity!.IsRevoked.ShouldBeFalse();
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private Fixture CreateFixture(
        string credential,
        Guid? organizationUnitId = null,
        BranchBoxStatus enrollmentStatus = BranchBoxStatus.Active)
    {
        var boxId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var localOrganizationUnitId = Guid.NewGuid();
        var responseOrganizationUnitId = organizationUnitId ?? localOrganizationUnitId;
        var options = Options.Create(new BranchBoxCloudAgentOptions { IdentityDirectory = _directory });
        var paths = new BranchBoxPaths(options);
        var client = new FakeCloudClient
        {
            EnrollmentResult = new EnrollBranchBoxResultDto
            {
                BoxId = boxId,
                TenantId = tenantId,
                OrganizationUnitId = responseOrganizationUnitId,
                Credential = credential,
                Status = enrollmentStatus
            }
        };
        var store = new MemoryIdentityStore();
        var clock = new FakeClock();
        var agent = new BranchBoxCloudAgent(
            client,
            store,
            new FakeCollector(),
            new BranchBoxRuntimeInfo(),
            Options.Create(new BranchBoxOptions
            {
                BoxId = boxId.ToString(),
                TenantId = tenantId,
                OrganizationUnitId = localOrganizationUnitId
            }),
            paths,
            TimeProvider.System,
            clock);

        return new Fixture(agent, client, store, clock, paths, boxId, tenantId, localOrganizationUnitId);
    }

    private static BranchBoxIdentity CreatePersistedIdentity(Fixture fixture) => new()
    {
        BoxId = fixture.BoxId,
        TenantId = fixture.TenantId,
        OrganizationUnitId = fixture.OrganizationUnitId,
        Credential = "credential",
        ProvisionedAt = DateTime.UtcNow
    };

    /// <summary>bkz. REST-319 - provizyonlanmış ama henüz aktive edilmemiş kutu.</summary>
    private static BranchBoxIdentity CreatePendingIdentity(Fixture fixture) => new()
    {
        BoxId = fixture.BoxId,
        TenantId = fixture.TenantId,
        OrganizationUnitId = fixture.OrganizationUnitId,
        Credential = "credential",
        ProvisionedAt = DateTime.UtcNow,
        ActivationPending = true
    };

    private sealed record Fixture(
        BranchBoxCloudAgent Agent,
        FakeCloudClient Client,
        MemoryIdentityStore Store,
        FakeClock Clock,
        BranchBoxPaths Paths,
        Guid BoxId,
        Guid TenantId,
        Guid OrganizationUnitId);

    private sealed class FakeCloudClient : IBranchBoxCloudClient
    {
        public EnrollBranchBoxResultDto EnrollmentResult { get; init; } = new();
        public BranchBoxHeartbeatResultDto HeartbeatResult { get; set; } = new()
        {
            Accepted = true,
            ServerTime = DateTime.UtcNow
        };
        public Exception? HeartbeatException { get; set; }
        public EnrollBranchBoxDto? EnrollmentRequest { get; private set; }
        public BranchBoxHeartbeatDto? HeartbeatRequest { get; private set; }

        public Task<EnrollBranchBoxResultDto> EnrollAsync(EnrollBranchBoxDto request, CancellationToken cancellationToken = default)
        {
            EnrollmentRequest = request;
            return Task.FromResult(EnrollmentResult);
        }

        public Task<BranchBoxHeartbeatResultDto> HeartbeatAsync(BranchBoxHeartbeatDto request, CancellationToken cancellationToken = default)
        {
            HeartbeatRequest = request;
            if (HeartbeatException != null)
            {
                throw HeartbeatException;
            }
            return Task.FromResult(HeartbeatResult);
        }
    }

    private sealed class FakeCollector : IBranchBoxHeartbeatCollector
    {
        public Task<BranchBoxHeartbeatSnapshot> CollectAsync(string? lastCloudError, string credential, CancellationToken cancellationToken = default) =>
            Task.FromResult(new BranchBoxHeartbeatSnapshot
            {
                QueueDepth = 7,
                TerminalCount = 2,
                CatalogAgeSeconds = 90,
                IsCatalogStale = true,
                CatalogConsecutiveFailureCount = 3,
                PendingSyncCommandCount = 11,
                OldestPendingSyncCommandAgeSeconds = 120,
                DeadLetteredSyncCommandCount = 2,
                LastCommandSyncSuccessAt = DateTime.UtcNow,
                BoxTime = DateTime.UtcNow,
                ClockStatus = BranchBoxClockStatus.Warning,
                ClockDriftMilliseconds = 45_000,
                TerminalClockWarningCount = 1
            });
    }

    private sealed class FakeClock : IBranchBoxClock
    {
        public DateTime Now => DateTime.UtcNow;
        public DateTime? SynchronizedAt { get; private set; }

        public BranchBoxClockSnapshot GetSnapshot() => new(
            BranchBoxClockStatus.Unsynchronized, Now, SynchronizedAt, null, null, 0, null);

        public void Synchronize(DateTime serverTime, TimeSpan roundTrip) => SynchronizedAt = serverTime;
    }

    private sealed class MemoryIdentityStore : IBranchBoxIdentityStore
    {
        public BranchBoxIdentity? Identity { get; set; }

        public Task<BranchBoxIdentity?> ReadAsync(CancellationToken cancellationToken = default) => Task.FromResult(Identity);

        public Task SaveAsync(BranchBoxIdentity identity, CancellationToken cancellationToken = default)
        {
            Identity = identity;
            return Task.CompletedTask;
        }

        public Task MarkRevokedAsync(DateTime revokedAt, CancellationToken cancellationToken = default)
        {
            var identity = Identity!;
            Identity = new BranchBoxIdentity
            {
                BoxId = identity.BoxId,
                TenantId = identity.TenantId,
                OrganizationUnitId = identity.OrganizationUnitId,
                Credential = identity.Credential,
                ProvisionedAt = identity.ProvisionedAt,
                RevokedAt = revokedAt
            };
            return Task.CompletedTask;
        }
    }
}
