using System;
using System.Linq;
using System.Threading.Tasks;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Security;
using Restaurant.Shared.Settings;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.SettingManagement;
using Xunit;

namespace Restaurant.Shared.Tests.DomainServices;

/// <summary>bkz. REST-231 - kilitleme/PIN ile açma/N deneme eşiği/çıkışta kilit temizleme akışları.</summary>
public class UserSessionLockManager_Tests : SharedIntegrationTestBase
{
    private readonly UserSessionLockManager _sessionLockManager;
    private readonly UserPinManager _pinManager;
    private readonly IRepository<UserSessionLock, Guid> _repository;
    private readonly IRepository<SessionLockAuditLog, Guid> _auditLogRepository;
    private readonly ISettingManager _settingManager;

    public UserSessionLockManager_Tests()
    {
        _sessionLockManager = GetRequiredService<UserSessionLockManager>();
        _pinManager = GetRequiredService<UserPinManager>();
        _repository = GetRequiredService<IRepository<UserSessionLock, Guid>>();
        _auditLogRepository = GetRequiredService<IRepository<SessionLockAuditLog, Guid>>();
        _settingManager = GetRequiredService<ISettingManager>();
    }

    [Fact]
    public async Task LockAsync_Should_Mark_The_User_As_Locked()
    {
        var userId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            (await _sessionLockManager.IsLockedAsync(userId)).ShouldBeFalse();

            await _sessionLockManager.LockAsync(userId);

            (await _sessionLockManager.IsLockedAsync(userId)).ShouldBeTrue();
        });
    }

    [Fact]
    public async Task LockAsync_Should_Be_Idempotent_When_Already_Locked()
    {
        var userId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _sessionLockManager.LockAsync(userId);
            await _sessionLockManager.LockAsync(userId);

            (await _sessionLockManager.IsLockedAsync(userId)).ShouldBeTrue();
        });
    }

    [Fact]
    public async Task UnlockWithPinAsync_Should_Unlock_When_Pin_Is_Correct()
    {
        var userId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _pinManager.SetInitialPinAsync(userId, "1234");
            await _sessionLockManager.LockAsync(userId);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            await _sessionLockManager.UnlockWithPinAsync(userId, "1234");

            (await _sessionLockManager.IsLockedAsync(userId)).ShouldBeFalse();
        });
    }

    [Fact]
    public async Task UnlockWithPinAsync_Should_Throw_When_Pin_Is_Wrong_And_Keep_Locked()
    {
        var userId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _pinManager.SetInitialPinAsync(userId, "1234");
            await _sessionLockManager.LockAsync(userId);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _sessionLockManager.UnlockWithPinAsync(userId, "0000");
            });

            exception.Code.ShouldBe("Shared:SessionLock:InvalidPin");
        });

        await WithUnitOfWorkAsync(async () =>
        {
            (await _sessionLockManager.IsLockedAsync(userId)).ShouldBeTrue();
        });
    }

    [Fact]
    public async Task UnlockWithPinAsync_Should_Throw_When_The_Session_Is_Not_Locked()
    {
        var userId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _pinManager.SetInitialPinAsync(userId, "1234");

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _sessionLockManager.UnlockWithPinAsync(userId, "1234");
            });

            exception.Code.ShouldBe("Shared:SessionLock:NotLocked");
        });
    }

    /// <summary>bkz. Jira kabul kriteri - N başarısız denemede PIN yolu kapanır; ABP AccessFailedCount ETKİLENMEZ.</summary>
    [Fact]
    public async Task UnlockWithPinAsync_Should_Close_The_Pin_Path_After_Max_Attempts_Without_Touching_Identity_AccessFailedCount()
    {
        var userId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _settingManager.SetForCurrentTenantAsync(SharedSettings.MaxPinUnlockAttempts, "3");
        });

        await WithUnitOfWorkAsync(async () =>
        {
            await _pinManager.SetInitialPinAsync(userId, "1234");
            await _sessionLockManager.LockAsync(userId);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            for (var i = 0; i < 3; i++)
            {
                var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
                {
                    await _sessionLockManager.UnlockWithPinAsync(userId, "0000");
                });

                exception.Code.ShouldBe("Shared:SessionLock:InvalidPin");
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            // Dördüncü deneme - doğru PIN girilse bile artık PIN yolu kapalı.
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _sessionLockManager.UnlockWithPinAsync(userId, "1234");
            });

            exception.Code.ShouldBe("Shared:SessionLock:PinAttemptsExceeded");
        });

        await WithUnitOfWorkAsync(async () =>
        {
            (await _sessionLockManager.IsLockedAsync(userId)).ShouldBeTrue();
        });
    }

    /// <summary>bkz. REST-234 - kilitleme/açma/başarısız deneme denetim kaydına yazılır: kim, ne zaman, hangi terminal (IP).</summary>
    [Fact]
    public async Task LockAsync_Should_Write_An_Audit_Log_Entry()
    {
        var userId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _sessionLockManager.LockAsync(userId, "10.0.0.5");

            var log = (await _auditLogRepository.GetListAsync(x => x.UserId == userId)).Single();
            log.EventType.ShouldBe(SessionLockEventType.Locked);
            log.IpAddress.ShouldBe("10.0.0.5");
        });
    }

    [Fact]
    public async Task UnlockWithPinAsync_Should_Write_Unlocked_On_Success_And_FailedPinAttempt_On_Failure()
    {
        var userId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _pinManager.SetInitialPinAsync(userId, "1234");
            await _sessionLockManager.LockAsync(userId);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _sessionLockManager.UnlockWithPinAsync(userId, "0000", "10.0.0.9");
            });
        });

        await WithUnitOfWorkAsync(async () =>
        {
            await _sessionLockManager.UnlockWithPinAsync(userId, "1234", "10.0.0.9");
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var logs = await _auditLogRepository.GetListAsync(x => x.UserId == userId);

            logs.ShouldContain(x => x.EventType == SessionLockEventType.FailedPinAttempt && x.IpAddress == "10.0.0.9");
            logs.ShouldContain(x => x.EventType == SessionLockEventType.Unlocked && x.IpAddress == "10.0.0.9");
        });
    }

    [Fact]
    public async Task UnlockWithPinAsync_Should_Report_Remaining_Attempts_On_Invalid_Pin()
    {
        var userId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _settingManager.SetForCurrentTenantAsync(SharedSettings.MaxPinUnlockAttempts, "5");
            await _pinManager.SetInitialPinAsync(userId, "1234");
            await _sessionLockManager.LockAsync(userId);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _sessionLockManager.UnlockWithPinAsync(userId, "0000");
            });

            exception.Data["RemainingAttempts"].ShouldBe(4);
            exception.Data["MaxAttempts"].ShouldBe(5);
        });
    }

    [Fact]
    public async Task UnlockAsync_Should_Clear_The_Lock_Unconditionally_And_Be_Idempotent()
    {
        var userId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _sessionLockManager.LockAsync(userId);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            await _sessionLockManager.UnlockAsync(userId);
            await _sessionLockManager.UnlockAsync(userId);

            (await _sessionLockManager.IsLockedAsync(userId)).ShouldBeFalse();

            // bkz. REST-234 - koşulsuz açma (logout) yalnızca gerçekten kilitliyken loglanır;
            // ikinci (zaten kilitsiz) çağrı ikinci bir kayıt YAZMAZ.
            var unlockLogs = (await _auditLogRepository.GetListAsync(x => x.UserId == userId))
                .Where(x => x.EventType == SessionLockEventType.Unlocked)
                .ToList();
            unlockLogs.Count.ShouldBe(1);
        });
    }
}
