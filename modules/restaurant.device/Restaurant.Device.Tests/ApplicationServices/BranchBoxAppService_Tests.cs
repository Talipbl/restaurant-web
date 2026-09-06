using Restaurant.Devices.Dtos;
using Restaurant.Devices.Enums;
using Restaurant.Devices.Services;
using Shouldly;
using System;
using System.Threading.Tasks;
using Volo.Abp.Domain.Entities;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Restaurant.Devices.Tests.ApplicationServices;

/// <summary>
/// bkz. REST-281 - kutu kayıt defterinin uygulama katmanı. Ağırlık, kutunun kendi çağırdığı
/// uç noktalarda: provizyon ve heartbeat.
/// </summary>
public class BranchBoxAppService_Tests : DevicesIntegrationTestBase
{
    private readonly IBranchBoxAppService _appService;

    public BranchBoxAppService_Tests()
    {
        _appService = GetRequiredService<IBranchBoxAppService>();
    }

    [Fact]
    public async Task Create_Should_Return_Box_As_Pending_And_Offline()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var box = await CreateBoxAsync();

            box.Status.ShouldBe(BranchBoxStatus.Pending);
            box.IsOnline.ShouldBeFalse();
            box.LastSeenAt.ShouldBeNull();
        });
    }

    /// <summary>Provizyon: kutu token'ı verir, kalıcı sırrı alır ve heartbeat gönderebilir hâle gelir.</summary>
    [Fact]
    public async Task Enroll_Then_Heartbeat_Should_Bring_Box_Online()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var box = await CreateBoxAsync();
            var token = await _appService.IssueEnrollmentTokenAsync(box.Id);

            var enrolled = await _appService.EnrollAsync(new EnrollBranchBoxDto
            {
                BoxId = box.Id,
                EnrollmentToken = token.Secret
            });

            enrolled.BoxId.ShouldBe(box.Id);
            enrolled.TenantId.ShouldBeNull();
            enrolled.OrganizationUnitId.ShouldBe(box.OrganizationUnitId);

            var result = await _appService.HeartbeatAsync(new BranchBoxHeartbeatDto
            {
                BoxId = box.Id,
                Credential = enrolled.Credential,
                Version = "1.0.0",
                OperatingSystem = "Windows 11",
                QueueDepth = 3,
                TerminalCount = 2,
                CatalogVersion = new DateTime(2026, 9, 5, 8, 0, 0, DateTimeKind.Utc),
                CatalogLastSuccessAt = new DateTime(2026, 9, 5, 8, 1, 0, DateTimeKind.Utc),
                CatalogLastAttemptAt = new DateTime(2026, 9, 5, 8, 2, 0, DateTimeKind.Utc),
                CatalogAgeSeconds = 60,
                IsCatalogStale = false,
                CatalogConsecutiveFailureCount = 0,
                PendingSyncCommandCount = 8,
                OldestPendingSyncCommandAgeSeconds = 75,
                DeadLetteredSyncCommandCount = 1,
                LastCommandSyncSuccessAt = new DateTime(2026, 9, 5, 8, 3, 0, DateTimeKind.Utc),
                BoxTime = new DateTime(2026, 9, 5, 8, 4, 0, DateTimeKind.Utc),
                ClockStatus = BranchBoxClockStatus.Warning,
                ClockLastSynchronizedAt = new DateTime(2026, 9, 5, 8, 3, 30, DateTimeKind.Utc),
                ClockDriftMilliseconds = 45_000,
                ClockRoundTripMilliseconds = 70,
                ClockBackwardJumpCount = 1,
                ClockLastBackwardJumpAt = new DateTime(2026, 9, 5, 7, 0, 0, DateTimeKind.Utc),
                TerminalClockWarningCount = 2
            });

            result.Accepted.ShouldBeTrue();
            result.IsRevoked.ShouldBeFalse();

            var reloaded = await _appService.GetAsync(box.Id);
            reloaded.Status.ShouldBe(BranchBoxStatus.Active);
            reloaded.IsOnline.ShouldBeTrue();
            reloaded.LastQueueDepth.ShouldBe(3);
            reloaded.ReportedVersion.ShouldBe("1.0.0");
            reloaded.CatalogAgeSeconds.ShouldBe(60);
            reloaded.CatalogVersion.ShouldBe(new DateTime(2026, 9, 5, 8, 0, 0, DateTimeKind.Utc));
            reloaded.PendingSyncCommandCount.ShouldBe(8);
            reloaded.OldestPendingSyncCommandAgeSeconds.ShouldBe(75);
            reloaded.DeadLetteredSyncCommandCount.ShouldBe(1);
            reloaded.LastCommandSyncSuccessAt.ShouldBe(new DateTime(2026, 9, 5, 8, 3, 0, DateTimeKind.Utc));
            reloaded.ClockStatus.ShouldBe(BranchBoxClockStatus.Warning);
            reloaded.ClockDriftMilliseconds.ShouldBe(45_000);
            reloaded.ClockRoundTripMilliseconds.ShouldBe(70);
            reloaded.ClockBackwardJumpCount.ShouldBe(1);
            reloaded.TerminalClockWarningCount.ShouldBe(2);
        });
    }

    /// <summary>Yanlış sırla gelen heartbeat kabul edilmez ve kutunun durumunu değiştirmez.</summary>
    [Fact]
    public async Task Heartbeat_With_Wrong_Credential_Should_Not_Be_Accepted()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var box = await CreateBoxAsync();
            var token = await _appService.IssueEnrollmentTokenAsync(box.Id);
            await _appService.EnrollAsync(new EnrollBranchBoxDto
            {
                BoxId = box.Id,
                EnrollmentToken = token.Secret
            });

            var result = await _appService.HeartbeatAsync(new BranchBoxHeartbeatDto
            {
                BoxId = box.Id,
                Credential = "yanlis-sir",
                QueueDepth = 9
            });

            result.Accepted.ShouldBeFalse();
            result.IsRevoked.ShouldBeFalse();

            var reloaded = await _appService.GetAsync(box.Id);
            reloaded.LastQueueDepth.ShouldBe(0);
            reloaded.IsOnline.ShouldBeFalse();
        });
    }

    /// <summary>
    /// İptal edilmiş kutuya bu durum AÇIKÇA bildirilir: kutu "ulaşamıyorum" ile "tanınmıyorum"
    /// durumlarını ayırt edip vardiya sonunda kilitlenebilmeli (bkz. ADR.md → revoke).
    /// </summary>
    [Fact]
    public async Task Heartbeat_Of_Revoked_Box_Should_Report_Revoked()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var box = await CreateBoxAsync();
            var token = await _appService.IssueEnrollmentTokenAsync(box.Id);
            var enrolled = await _appService.EnrollAsync(new EnrollBranchBoxDto
            {
                BoxId = box.Id,
                EnrollmentToken = token.Secret
            });

            await _appService.RevokeAsync(box.Id, new RevokeBranchBoxDto { Reason = "kutu çalındı" });

            var result = await _appService.HeartbeatAsync(new BranchBoxHeartbeatDto
            {
                BoxId = box.Id,
                Credential = enrolled.Credential
            });

            result.Accepted.ShouldBeFalse();
            result.IsRevoked.ShouldBeTrue();
        });
    }

    /// <summary>Bilinmeyen kutu için "iptal edildi" DENMEZ - var olmayan bir kaydın durumu sızdırılmamalı.</summary>
    [Fact]
    public async Task Heartbeat_Of_Unknown_Box_Should_Not_Claim_Revocation()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var result = await _appService.HeartbeatAsync(new BranchBoxHeartbeatDto
            {
                BoxId = Guid.NewGuid(),
                Credential = "herhangi"
            });

            result.Accepted.ShouldBeFalse();
            result.IsRevoked.ShouldBeFalse();
        });
    }

    [Fact]
    public async Task Enrollment_And_Heartbeat_Should_Not_Cross_Tenant_Boundary()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        Guid boxId = Guid.Empty;
        string token = string.Empty;
        var currentTenant = GetRequiredService<ICurrentTenant>();

        using (currentTenant.Change(tenantA))
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var box = await CreateBoxAsync("Kiracı A Kutusu");
                boxId = box.Id;
                token = (await _appService.IssueEnrollmentTokenAsync(box.Id)).Secret;
            });
        }

        using (currentTenant.Change(tenantB))
        {
            await WithUnitOfWorkAsync(async () =>
            {
                await Should.ThrowAsync<EntityNotFoundException>(() => _appService.EnrollAsync(
                    new EnrollBranchBoxDto { BoxId = boxId, EnrollmentToken = token }));

                var heartbeat = await _appService.HeartbeatAsync(new BranchBoxHeartbeatDto
                {
                    BoxId = boxId,
                    Credential = "credential"
                });
                heartbeat.Accepted.ShouldBeFalse();
                heartbeat.IsRevoked.ShouldBeFalse();
            });
        }
    }

    [Fact]
    public async Task GetList_Should_Return_Boxes_Across_Branches()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            await CreateBoxAsync("Kadıköy");
            await CreateBoxAsync("Beşiktaş");

            var list = await _appService.GetListAsync();

            list.Count.ShouldBeGreaterThanOrEqualTo(2);
        });
    }

    private Task<BranchBoxDto> CreateBoxAsync(string name = "Test Kutusu")
    {
        return _appService.CreateAsync(new CreateBranchBoxDto
        {
            OrganizationUnitId = Guid.NewGuid(),
            Name = name
        });
    }
}
