using Restaurant.Devices.Bootstrap;
using Restaurant.Devices.Dtos;
using Restaurant.Devices.Enums;
using Volo.Abp.SettingManagement;
using Restaurant.Devices.Services;
using Shouldly;
using System;
using System.Threading.Tasks;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Identity;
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

    /// <summary>
    /// bkz. REST-322 - kurulum, provizyon ve geçişin yürütülmesi host yüzeyine taşındı; kiracı
    /// yüzeyinde görme ve kutunun kendi çağırdığı uçlar kaldı.
    /// </summary>
    private readonly IHostBranchBoxAppService _hostAppService;

    private readonly ISettingManager _settingManager;

    public BranchBoxAppService_Tests()
    {
        _appService = GetRequiredService<IBranchBoxAppService>();
        _hostAppService = GetRequiredService<IHostBranchBoxAppService>();
        _settingManager = GetRequiredService<ISettingManager>();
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
            var token = await _hostAppService.IssueEnrollmentTokenAsync(box.Id);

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

    /// <summary>
    /// bkz. REST-320 - aktarım ilerlemesi heartbeat ile gelir ve kutu detayında dışarı verilir;
    /// FED-182'nin bölüm bazlı ilerleme göstergesi bu alanları okur.
    /// </summary>
    [Fact]
    public async Task Heartbeat_Should_Expose_Bootstrap_Progress_On_Box_Detail()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var box = await CreateBoxAsync();
            var token = await _hostAppService.IssueEnrollmentTokenAsync(box.Id);
            var enrolled = await _appService.EnrollAsync(new EnrollBranchBoxDto
            {
                BoxId = box.Id,
                EnrollmentToken = token.Secret
            });

            var packageId = Guid.NewGuid();
            var result = await _appService.HeartbeatAsync(new BranchBoxHeartbeatDto
            {
                BoxId = box.Id,
                Credential = enrolled.Credential,
                Version = "1.0.0",
                Bootstrap = new BranchBoxBootstrapTelemetry
                {
                    PackageId = packageId,
                    RunStatus = BranchBoxBootstrapRunStatus.Running,
                    AppliedSectionCount = 12,
                    AppliedRecordCount = 98_765,
                    CurrentSectionName = "StockTransactions",
                    StartedAt = new DateTime(2026, 9, 5, 7, 0, 0, DateTimeKind.Utc),
                    LastAppliedAt = new DateTime(2026, 9, 5, 7, 40, 0, DateTimeKind.Utc),
                    FinalWatermark = new DateTime(2026, 9, 5, 6, 55, 0, DateTimeKind.Utc)
                }
            });

            result.Accepted.ShouldBeTrue();

            var reloaded = await _appService.GetAsync(box.Id);
            reloaded.BootstrapRunPackageId.ShouldBe(packageId);
            reloaded.BootstrapRunStatus.ShouldBe(BranchBoxBootstrapRunStatus.Running);
            reloaded.BootstrapRunAppliedSectionCount.ShouldBe(12);
            reloaded.BootstrapRunAppliedRecordCount.ShouldBe(98_765);
            reloaded.BootstrapRunCurrentSectionName.ShouldBe("StockTransactions");
            reloaded.BootstrapRunStartedAt.ShouldBe(new DateTime(2026, 9, 5, 7, 0, 0, DateTimeKind.Utc));
            reloaded.BootstrapRunLastAppliedAt.ShouldBe(new DateTime(2026, 9, 5, 7, 40, 0, DateTimeKind.Utc));
            reloaded.BootstrapRunWatermark.ShouldBe(new DateTime(2026, 9, 5, 6, 55, 0, DateTimeKind.Utc));
        });
    }

    /// <summary>
    /// bkz. REST-320 kabul kriteri 2 - REST-320 öncesi sürüm çalıştıran kutunun heartbeat'inde
    /// bootstrap bölümü hiç yoktur; bulut bunu hataya çevirmez, kutuyu çevrimiçi saymaya
    /// devam eder.
    /// </summary>
    [Fact]
    public async Task Heartbeat_From_Older_Box_Without_Bootstrap_Should_Be_Accepted()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var box = await CreateBoxAsync();
            var token = await _hostAppService.IssueEnrollmentTokenAsync(box.Id);
            var enrolled = await _appService.EnrollAsync(new EnrollBranchBoxDto
            {
                BoxId = box.Id,
                EnrollmentToken = token.Secret
            });

            var result = await _appService.HeartbeatAsync(new BranchBoxHeartbeatDto
            {
                BoxId = box.Id,
                Credential = enrolled.Credential,
                Version = "1.0.0",
                QueueDepth = 1,
                TerminalCount = 1
            });

            result.Accepted.ShouldBeTrue();
            result.IsRevoked.ShouldBeFalse();

            var reloaded = await _appService.GetAsync(box.Id);
            reloaded.IsOnline.ShouldBeTrue();
            reloaded.BootstrapRunStatus.ShouldBeNull();
            reloaded.BootstrapRunPackageId.ShouldBeNull();
            reloaded.BootstrapRunAppliedSectionCount.ShouldBe(0);
        });
    }

    /// <summary>
    /// bkz. REST-320 - <b>regresyon.</b> Bootstrap bekleyen kutu (<c>Enrolled</c>) heartbeat
    /// gönderebilmeli. Uç nokta kimliği varsayılan <c>Active</c> seviyesiyle doğruladığı için
    /// bu istek reddediliyordu: aktarım ilerlemesi buluta hiç akmıyor, üstelik kutu aktivasyonu
    /// da öğrenemiyordu (aktivasyon heartbeat CEVABINDAKİ <c>Status</c> ile dönüyor).
    ///
    /// <para>
    /// Aynı soruyu soran domain testi (<c>Heartbeat_Should_Be_Accepted_While_Bootstrapping</c>)
    /// yeşildi ve yeşil kalmaya devam ediyordu: manager'ı doğrudan çağırdığı için uç noktadaki
    /// kimlik kapısını hiç geçmiyor. Bu yüzden test <b>uygulama katmanında</b>.
    /// </para>
    /// </summary>
    [Fact]
    public async Task Heartbeat_Should_Be_Accepted_While_Box_Is_Awaiting_Bootstrap()
    {
        await _settingManager.SetForCurrentTenantAsync(
            DevicesSettings.RequireBootstrapBeforeActivation, "true");

        await WithUnitOfWorkAsync(async () =>
        {
            var box = await CreateBoxAsync();
            var token = await _hostAppService.IssueEnrollmentTokenAsync(box.Id);
            var enrolled = await _appService.EnrollAsync(new EnrollBranchBoxDto
            {
                BoxId = box.Id,
                EnrollmentToken = token.Secret
            });

            // Yazma otoritesi HENÜZ kutuda değil; kimlik ise geçerli.
            enrolled.Status.ShouldBe(BranchBoxStatus.Enrolled);

            var result = await _appService.HeartbeatAsync(new BranchBoxHeartbeatDto
            {
                BoxId = box.Id,
                Credential = enrolled.Credential,
                Version = "1.0.0",
                Bootstrap = new BranchBoxBootstrapTelemetry
                {
                    RunStatus = BranchBoxBootstrapRunStatus.Running,
                    AppliedSectionCount = 2,
                    AppliedRecordCount = 30,
                    CurrentSectionName = "Catalog"
                }
            });

            result.Accepted.ShouldBeTrue();
            result.IsRevoked.ShouldBeFalse();

            // Kutunun aktivasyonu öğrendiği tek düzenli kanal bu alan.
            result.Status.ShouldBe(BranchBoxStatus.Enrolled);

            var reloaded = await _appService.GetAsync(box.Id);
            reloaded.IsOnline.ShouldBeTrue();
            reloaded.BootstrapRunAppliedSectionCount.ShouldBe(2);
            reloaded.BootstrapRunCurrentSectionName.ShouldBe("Catalog");
        });
    }

    /// <summary>Yanlış sırla gelen heartbeat kabul edilmez ve kutunun durumunu değiştirmez.</summary>
    [Fact]
    public async Task Heartbeat_With_Wrong_Credential_Should_Not_Be_Accepted()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var box = await CreateBoxAsync();
            var token = await _hostAppService.IssueEnrollmentTokenAsync(box.Id);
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
            var token = await _hostAppService.IssueEnrollmentTokenAsync(box.Id);
            var enrolled = await _appService.EnrollAsync(new EnrollBranchBoxDto
            {
                BoxId = box.Id,
                EnrollmentToken = token.Secret
            });

            // bkz. REST-321 - enrollment kutuyu doğrudan Active yaptığı için (bayrak kapalı)
            // normal iptal reddedilir; aktif kutunun yolu acil iptaldir.
            await _hostAppService.EmergencyRevokeAsync(box.Id, new RevokeBranchBoxDto { Reason = "kutu çalındı" });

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
                token = (await _hostAppService.IssueEnrollmentTokenAsync(box.Id)).Secret;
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

    /// <summary>
    /// Host'un kutu kaydı modalı şubeleri bu uçtan alır: host bağlamındaki çağrı, seçilen
    /// kiracının şubelerini döndürmeli, başka kiracınınkini döndürmemeli.
    /// </summary>
    [Fact]
    public async Task GetTenantOrganizationUnits_Should_Return_Only_That_Tenants_Units()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var currentTenant = GetRequiredService<ICurrentTenant>();
        var ouManager = GetRequiredService<OrganizationUnitManager>();

        Guid kadikoyId = Guid.Empty;
        await WithUnitOfWorkAsync(async () =>
        {
            using (currentTenant.Change(tenantA))
            {
                var kadikoy = new OrganizationUnit(Guid.NewGuid(), "Kadıköy", tenantId: tenantA);
                await ouManager.CreateAsync(kadikoy);
                kadikoyId = kadikoy.Id;
            }

            using (currentTenant.Change(tenantB))
            {
                await ouManager.CreateAsync(new OrganizationUnit(Guid.NewGuid(), "Çankaya", tenantId: tenantB));
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var units = await _hostAppService.GetTenantOrganizationUnitsAsync(tenantA);

            units.Count.ShouldBe(1);
            units[0].Id.ShouldBe(kadikoyId);
            units[0].DisplayName.ShouldBe("Kadıköy");
            units[0].Code.ShouldNotBeNullOrEmpty();
        });
    }

    private Task<BranchBoxDto> CreateBoxAsync(string name = "Test Kutusu")
    {
        return _hostAppService.CreateAsync(new HostCreateBranchBoxDto
        {
            OrganizationUnitId = Guid.NewGuid(),
            Name = name
        });
    }
}
