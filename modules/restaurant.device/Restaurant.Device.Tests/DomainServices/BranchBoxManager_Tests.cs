using Restaurant.Devices.Bootstrap;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using Restaurant.Devices.Services;
using Shouldly;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Devices.Tests.DomainServices;

/// <summary>
/// Şube kutusunun bulut tarafındaki yaşam döngüsü: kayıt, provizyon, rotasyon,
/// iptal ve heartbeat.
/// </summary>
public class BranchBoxManager_Tests : DevicesIntegrationTestBase
{
    private readonly BranchBoxManager _manager;
    private readonly IRepository<BranchBox, Guid> _boxRepository;

    public BranchBoxManager_Tests()
    {
        _manager = GetRequiredService<BranchBoxManager>();
        _boxRepository = GetRequiredService<IRepository<BranchBox, Guid>>();
    }

    /* ========================================
     * KAYIT
     * ======================================== */

    [Fact]
    public async Task Create_Should_Register_Box_As_Pending()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var box = await _manager.CreateAsync(Guid.NewGuid(), "Kadıköy Kutusu");

            box.Status.ShouldBe(BranchBoxStatus.Pending);
            box.CredentialHash.ShouldBeNull();
        });
    }

    /// <summary>
    /// Kutu, şubenin tek yazma otoritesidir; iki aktif kutu aynı şubede aynı siparişleri kendi
    /// yerel veritabanında ayrı ayrı üretirdi.
    /// </summary>
    [Fact]
    public async Task Create_Should_Reject_Second_Active_Box_In_Same_Branch()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            await _manager.CreateAsync(branchId, "Birinci Kutu");

            var exception = await Assert.ThrowsAsync<BusinessException>(
                async () => await _manager.CreateAsync(branchId, "İkinci Kutu"));

            exception.Code.ShouldBe(DevicesErrorCodes.BranchBoxAlreadyExistsForBranch);
        });
    }

    /// <summary>Arızalı kutu iptal edilip yerine yenisi kurulabilmeli.</summary>
    [Fact]
    public async Task Create_Should_Allow_Replacement_After_Revoke()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var first = await _manager.CreateAsync(branchId, "Arızalı Kutu");
            await _manager.RevokeAsync(first.Id, "donanım arızası");

            var replacement = await _manager.CreateAsync(branchId, "Yedek Kutu");

            replacement.Id.ShouldNotBe(first.Id);
        });
    }

    /* ========================================
     * PROVİZYON (ENROLLMENT)
     * ======================================== */

    [Fact]
    public async Task Enroll_Should_Return_Credential_Once_And_Store_Only_Its_Hash()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var box = await _manager.CreateAsync(Guid.NewGuid(), "Kutu");
            var token = await _manager.IssueEnrollmentTokenAsync(box.Id);

            var (enrolled, credential) = await _manager.EnrollAsync(box.Id, token);

            enrolled.Status.ShouldBe(BranchBoxStatus.Enrolled);
            credential.ShouldNotBeNullOrWhiteSpace();

            // Sır düz metin SAKLANMAZ; kayıtta yalnızca hash'i vardır.
            var stored = await _boxRepository.GetAsync(box.Id);
            stored.CredentialHash.ShouldNotBeNull();
            stored.CredentialHash.ShouldNotBe(credential);

            (await _manager.ValidateCredentialAsync(box.Id, credential, BranchBoxAccessLevel.Connectable))
                .ShouldBeTrue();
        });
    }

    /// <summary>
    /// Aktarımsız doğrudan aktivasyon yolu yoktur: yeni kutu kimliğini alır, bağlanabilir, ama şubenin
    /// yazma otoritesini ancak geçişle devralır (AC-25).
    /// </summary>
    [Fact]
    public async Task Should_Leave_New_Box_Enrolled_After_Enrollment()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var box = await _manager.CreateAsync(Guid.NewGuid(), "Kutu");
            var token = await _manager.IssueEnrollmentTokenAsync(box.Id);

            var (enrolled, credential) = await _manager.EnrollAsync(box.Id, token);

            enrolled.Status.ShouldBe(BranchBoxStatus.Enrolled);
            enrolled.ActivatedAt.ShouldBeNull();

            var stored = await _boxRepository.GetAsync(box.Id);
            stored.Status.ShouldBe(BranchBoxStatus.Enrolled);
            stored.ActivatedAt.ShouldBeNull();

            (await _manager.ValidateCredentialAsync(box.Id, credential, BranchBoxAccessLevel.Connectable))
                .ShouldBeTrue();
            (await _manager.ValidateCredentialAsync(box.Id, credential, BranchBoxAccessLevel.Active))
                .ShouldBeFalse();
        });
    }

    /// <summary>
    /// Önceki sürümde aktive olmuş kutu bu değişiklikten sonra da aktiftir: heartbeat durumuna dokunmaz,
    /// kimliği aktif seviyede geçerli kalır (AC-26).
    /// </summary>
    [Fact]
    public async Task Should_Keep_Active_Box_Active_After_Heartbeat()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var box = await _manager.CreateAsync(Guid.NewGuid(), "Kutu");
            var token = await _manager.IssueEnrollmentTokenAsync(box.Id);
            var (_, credential) = await _manager.EnrollAsync(box.Id, token);
            await BranchBoxTestActivation.ActivateAsync(ServiceProvider, box.Id);
            var activatedAt = (await _boxRepository.GetAsync(box.Id)).ActivatedAt;

            await _manager.RecordHeartbeatAsync(box.Id, "1.2.3", "Windows 11", queueDepth: 0, terminalCount: 1, null);

            var stored = await _boxRepository.GetAsync(box.Id);
            stored.Status.ShouldBe(BranchBoxStatus.Active);
            stored.ActivatedAt.ShouldNotBeNull();
            stored.ActivatedAt.ShouldBe(activatedAt);
            stored.LastSeenAt.ShouldNotBeNull();
            (await _manager.ValidateCredentialAsync(box.Id, credential, BranchBoxAccessLevel.Active))
                .ShouldBeTrue();
        });
    }

    /// <summary>Token tek kullanımlıktır: sızan bir token ikinci bir kutuyu provizyonlayamaz.</summary>
    [Fact]
    public async Task Enrollment_Token_Should_Be_Single_Use()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var box = await _manager.CreateAsync(Guid.NewGuid(), "Kutu");
            var token = await _manager.IssueEnrollmentTokenAsync(box.Id);

            await _manager.EnrollAsync(box.Id, token);

            var exception = await Assert.ThrowsAsync<BusinessException>(
                async () => await _manager.EnrollAsync(box.Id, token));

            exception.Code.ShouldBe(DevicesErrorCodes.EnrollmentTokenInvalid);
        });
    }

    /// <summary>Süresi geçmiş token hiç kullanılmamış olsa da kabul edilmez.</summary>
    [Fact]
    public async Task Expired_Enrollment_Token_Should_Be_Rejected()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var box = await _manager.CreateAsync(Guid.NewGuid(), "Kutu");
            var token = await _manager.IssueEnrollmentTokenAsync(box.Id, TimeSpan.FromMilliseconds(-1));

            var exception = await Assert.ThrowsAsync<BusinessException>(
                async () => await _manager.EnrollAsync(box.Id, token));

            exception.Code.ShouldBe(DevicesErrorCodes.EnrollmentTokenExpired);
        });
    }

    [Fact]
    public async Task Enroll_Should_Reject_Wrong_Token()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var box = await _manager.CreateAsync(Guid.NewGuid(), "Kutu");
            await _manager.IssueEnrollmentTokenAsync(box.Id);

            var exception = await Assert.ThrowsAsync<BusinessException>(
                async () => await _manager.EnrollAsync(box.Id, "yanlis-token"));

            exception.Code.ShouldBe(DevicesErrorCodes.EnrollmentTokenInvalid);
        });
    }

    /* ========================================
     * ROTASYON VE İPTAL
     * ======================================== */

    [Fact]
    public async Task Rotate_Should_Invalidate_Previous_Credential()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var box = await _manager.CreateAsync(Guid.NewGuid(), "Kutu");
            var token = await _manager.IssueEnrollmentTokenAsync(box.Id);
            var (_, oldCredential) = await _manager.EnrollAsync(box.Id, token);
            await BranchBoxTestActivation.ActivateAsync(ServiceProvider, box.Id);

            var newCredential = await _manager.RotateCredentialAsync(box.Id);

            (await _manager.ValidateCredentialAsync(box.Id, newCredential)).ShouldBeTrue();
            (await _manager.ValidateCredentialAsync(box.Id, oldCredential)).ShouldBeFalse();
        });
    }

    /// <summary>İptal edilen kutu bağlanamaz ve sırrı kayıtta tutulmaz.</summary>
    [Fact]
    public async Task Revoke_Should_Block_Authentication_And_Clear_Credential()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var box = await _manager.CreateAsync(Guid.NewGuid(), "Kutu");
            var token = await _manager.IssueEnrollmentTokenAsync(box.Id);
            var (_, credential) = await _manager.EnrollAsync(box.Id, token);
            await BranchBoxTestActivation.ActivateAsync(ServiceProvider, box.Id);

            // Aktif kutunun normal iptali reddedilir; aktif kutunun yolu acil iptaldir.
            await _manager.EmergencyRevokeAsync(box.Id, "kutu çalındı");

            (await _manager.ValidateCredentialAsync(box.Id, credential)).ShouldBeFalse();

            var stored = await _boxRepository.GetAsync(box.Id);
            stored.Status.ShouldBe(BranchBoxStatus.Revoked);
            stored.CredentialHash.ShouldBeNull();
            stored.RevokeReason.ShouldBe("kutu çalındı");
        });
    }

    /// <summary>İptal edilmiş kayıt yeniden provizyonlanamaz; çalınan kutu sessizce diriltilemez.</summary>
    [Fact]
    public async Task Revoked_Box_Should_Not_Be_Re_Enrolled()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var box = await _manager.CreateAsync(Guid.NewGuid(), "Kutu");
            await _manager.RevokeAsync(box.Id, "kutu çalındı");

            var exception = await Assert.ThrowsAsync<BusinessException>(
                async () => await _manager.IssueEnrollmentTokenAsync(box.Id));

            exception.Code.ShouldBe(DevicesErrorCodes.BranchBoxRevoked);
        });
    }

    /* ========================================
     * HEARTBEAT
     * ======================================== */

    [Fact]
    public async Task Heartbeat_Should_Record_Version_And_Queue_Depth()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var box = await _manager.CreateAsync(Guid.NewGuid(), "Kutu");
            var token = await _manager.IssueEnrollmentTokenAsync(box.Id);
            await _manager.EnrollAsync(box.Id, token);

            await _manager.RecordHeartbeatAsync(box.Id, "1.2.3", "Windows 11", queueDepth: 4, terminalCount: 2, null);
            await _manager.RecordHeartbeatAsync(
                box.Id,
                "1.2.4",
                "Windows 11",
                queueDepth: 5,
                terminalCount: 2,
                null,
                pendingSyncCommandCount: 7,
                oldestPendingSyncCommandAgeSeconds: 90,
                deadLetteredSyncCommandCount: 1,
                lastCommandSyncSuccessAt: DateTime.UtcNow,
                clockStatus: BranchBoxClockStatus.Warning,
                clockLastSynchronizedAt: DateTime.UtcNow.AddMinutes(-1),
                clockDriftMilliseconds: 45_000,
                clockRoundTripMilliseconds: 80,
                clockBackwardJumpCount: 2,
                clockLastBackwardJumpAt: DateTime.UtcNow.AddMinutes(-2),
                terminalClockWarningCount: 1);

            var stored = await _boxRepository.GetAsync(box.Id);
            stored.ReportedVersion.ShouldBe("1.2.4");
            stored.LastQueueDepth.ShouldBe(5);
            stored.LastTerminalCount.ShouldBe(2);
            stored.LastSeenAt.ShouldNotBeNull();
            stored.PendingSyncCommandCount.ShouldBe(7);
            stored.OldestPendingSyncCommandAgeSeconds.ShouldBe(90);
            stored.DeadLetteredSyncCommandCount.ShouldBe(1);
            stored.LastCommandSyncSuccessAt.ShouldNotBeNull();
            stored.ClockStatus.ShouldBe(BranchBoxClockStatus.Warning);
            stored.ClockDriftMilliseconds.ShouldBe(45_000);
            stored.ClockRoundTripMilliseconds.ShouldBe(80);
            stored.ClockBackwardJumpCount.ShouldBe(2);
            stored.TerminalClockWarningCount.ShouldBe(1);

            (await _manager.IsOnlineAsync(box.Id)).ShouldBeTrue();
            (await _boxRepository.CountAsync(x => x.Id == box.Id)).ShouldBe(1);
        });
    }

    /// <summary>
    /// Aktarım ilerlemesi buluta yazılır: yönetici ekranı "Syncing" rozetinin
    /// ötesinde bölüm/kayıt ilerlemesini buradan görür.
    /// </summary>
    [Fact]
    public async Task Heartbeat_Should_Record_Bootstrap_Progress()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var box = await _manager.CreateAsync(Guid.NewGuid(), "Kutu");
            var token = await _manager.IssueEnrollmentTokenAsync(box.Id);
            await _manager.EnrollAsync(box.Id, token);

            var packageId = Guid.NewGuid();
            var startedAt = DateTime.UtcNow.AddMinutes(-20);
            var lastAppliedAt = DateTime.UtcNow.AddMinutes(-1);
            var watermark = DateTime.UtcNow.AddMinutes(-25);

            await _manager.RecordHeartbeatAsync(
                box.Id,
                "1.2.4",
                "Windows 11",
                queueDepth: 0,
                terminalCount: 1,
                null,
                bootstrap: new BranchBoxBootstrapTelemetry
                {
                    PackageId = packageId,
                    RunStatus = BranchBoxBootstrapRunStatus.Running,
                    AppliedSectionCount = 7,
                    AppliedRecordCount = 154_320,
                    CurrentSectionName = "Orders",
                    StartedAt = startedAt,
                    LastAppliedAt = lastAppliedAt,
                    FinalWatermark = watermark,
                    FailureCode = null
                });

            var stored = await _boxRepository.GetAsync(box.Id);
            stored.BootstrapRunPackageId.ShouldBe(packageId);
            stored.BootstrapRunStatus.ShouldBe(BranchBoxBootstrapRunStatus.Running);
            stored.BootstrapRunAppliedSectionCount.ShouldBe(7);
            stored.BootstrapRunAppliedRecordCount.ShouldBe(154_320);
            stored.BootstrapRunCurrentSectionName.ShouldBe("Orders");
            stored.BootstrapRunStartedAt.ShouldBe(startedAt);
            stored.BootstrapRunLastAppliedAt.ShouldBe(lastAppliedAt);
            stored.BootstrapRunWatermark.ShouldBe(watermark);
            stored.BootstrapRunFailureCode.ShouldBeNull();
        });
    }

    /// <summary>
    /// Aktarım telemetrisi göndermeyen eski kutu bilinen ilerlemeyi SİLMEZ: null "ilerleme yok"
    /// değil "bilgi yok"tur ve sıfırlamak ekranda aktarımı başa dönmüş gibi gösterirdi.
    /// </summary>
    [Fact]
    public async Task Heartbeat_Without_Bootstrap_Should_Keep_Last_Known_Progress()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var box = await _manager.CreateAsync(Guid.NewGuid(), "Kutu");
            var token = await _manager.IssueEnrollmentTokenAsync(box.Id);
            await _manager.EnrollAsync(box.Id, token);

            await _manager.RecordHeartbeatAsync(
                box.Id,
                "1.2.4",
                "Windows 11",
                queueDepth: 0,
                terminalCount: 1,
                null,
                bootstrap: new BranchBoxBootstrapTelemetry
                {
                    RunStatus = BranchBoxBootstrapRunStatus.Running,
                    AppliedSectionCount = 3,
                    AppliedRecordCount = 40
                });

            // Eski sürüm kutunun gönderdiği heartbeat: bootstrap bölümü hiç yok.
            await _manager.RecordHeartbeatAsync(
                box.Id, "1.2.4", "Windows 11", queueDepth: 0, terminalCount: 1, null);

            var stored = await _boxRepository.GetAsync(box.Id);
            stored.LastSeenAt.ShouldNotBeNull();
            stored.BootstrapRunStatus.ShouldBe(BranchBoxBootstrapRunStatus.Running);
            stored.BootstrapRunAppliedSectionCount.ShouldBe(3);
            stored.BootstrapRunAppliedRecordCount.ShouldBe(40);
        });
    }

    /// <summary>
    /// Kutunun bildirdiği metin kolon sınırını aşarsa KESİLİR, heartbeat
    /// reddedilmez: uzun bir bölüm adı yüzünden bildirimi düşürmek kutuyu bulutun gözünde
    /// sessizce çevrimdışı yapardı.
    /// </summary>
    [Fact]
    public async Task Heartbeat_Should_Truncate_Oversized_Bootstrap_Text()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var box = await _manager.CreateAsync(Guid.NewGuid(), "Kutu");
            var token = await _manager.IssueEnrollmentTokenAsync(box.Id);
            await _manager.EnrollAsync(box.Id, token);

            await _manager.RecordHeartbeatAsync(
                box.Id,
                "1.2.4",
                "Windows 11",
                queueDepth: 0,
                terminalCount: 1,
                null,
                bootstrap: new BranchBoxBootstrapTelemetry
                {
                    RunStatus = BranchBoxBootstrapRunStatus.Failed,
                    CurrentSectionName = new string('B', BranchBoxConsts.MaxSectionNameLength + 50),
                    FailureCode = new string('K', BranchBoxConsts.MaxFailureCodeLength + 50)
                });

            var stored = await _boxRepository.GetAsync(box.Id);
            stored.BootstrapRunCurrentSectionName!.Length.ShouldBe(BranchBoxConsts.MaxSectionNameLength);
            stored.BootstrapRunFailureCode!.Length.ShouldBe(BranchBoxConsts.MaxFailureCodeLength);
        });
    }

    /// <summary>Heartbeat gelmemiş kutu Offline görünür - ama bu "bozuk" demek DEĞİLDİR.</summary>
    [Fact]
    public async Task Box_Without_Heartbeat_Should_Be_Offline()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var box = await _manager.CreateAsync(Guid.NewGuid(), "Kutu");

            (await _manager.IsOnlineAsync(box.Id)).ShouldBeFalse();
        });
    }

    /// <summary>İptal edilmiş kutunun heartbeat'i kabul edilmez.</summary>
    [Fact]
    public async Task Revoked_Box_Should_Not_Record_Heartbeat()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var box = await _manager.CreateAsync(Guid.NewGuid(), "Kutu");
            var token = await _manager.IssueEnrollmentTokenAsync(box.Id);
            await _manager.EnrollAsync(box.Id, token);
            // Aktif kutunun iptal yolu acil iptaldir.
            await _manager.EmergencyRevokeAsync(box.Id, "şube kapandı");

            var exception = await Assert.ThrowsAsync<BusinessException>(
                async () => await _manager.RecordHeartbeatAsync(box.Id, "1.0.0", "Windows", 0, 0, null));

            // Heartbeat Active DEĞİL "bağlanabilir" ister (bootstrap yapan kutu da ilerlemesini
            // bildirmeli), o yüzden reddediliş kodu NotConnectable'dır: iptal edilmiş kutunun
            // heartbeat'i kabul edilmez.
            exception.Code.ShouldBe(DevicesErrorCodes.BranchBoxNotConnectable);
        });
    }
}
