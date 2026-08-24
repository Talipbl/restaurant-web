using System;
using System.Threading.Tasks;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using Restaurant.Shared.Security;
using Shouldly;
using Xunit;

namespace Restaurant.Shared.Tests.DomainServices;

/// <summary>
/// bkz. REST-234 - "Kilit kullanıcıya aittir, veriye değil": kilitleme/açma, açık kasa oturumunu
/// (ve dolayısıyla - aynı ilkeyle - açık adisyonları, ki Order modülü bu test host'unda YÜKLÜ
/// DEĞİL, bkz. SharedTestsModule) HİÇ ETKİLEMEMELİDİR. UserSessionLockManager'ın Lock/Unlock/
/// UnlockWithPin metotları yapısal olarak yalnızca UserSessionLock ve SessionLockAuditLog
/// tablolarına dokunur - bu test bunu CashSession üzerinden somut olarak kanıtlar.
/// </summary>
public class SessionLockOperationalIsolation_Tests : SharedIntegrationTestBase
{
    private readonly UserSessionLockManager _sessionLockManager;
    private readonly UserPinManager _pinManager;
    private readonly CashSessionManager _cashSessionManager;

    public SessionLockOperationalIsolation_Tests()
    {
        _sessionLockManager = GetRequiredService<UserSessionLockManager>();
        _pinManager = GetRequiredService<UserPinManager>();
        _cashSessionManager = GetRequiredService<CashSessionManager>();
    }

    [Fact]
    public async Task Locking_And_Unlocking_A_User_Should_Not_Affect_Their_Open_Cash_Session()
    {
        var ouId = Guid.NewGuid();
        var cashierId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _pinManager.SetInitialPinAsync(cashierId, "1234");
            await _cashSessionManager.OpenSessionAsync(ouId, cashierId, openingFloat: 200m, cashierId, DateTime.UtcNow);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            await _sessionLockManager.LockAsync(cashierId);
            await _sessionLockManager.UnlockWithPinAsync(cashierId, "1234");
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var session = await _cashSessionManager.GetOpenSessionAsync(cashierId);

            session.ShouldNotBeNull();
            session!.Status.ShouldBe(CashSessionStatus.Open);
            session.OrganizationUnitId.ShouldBe(ouId);
        });
    }
}
