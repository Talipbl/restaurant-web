using System;
using System.Threading.Tasks;
using Restaurant.Shared.Authority;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Shared.Tests.DomainServices;

/// <summary>
/// bkz. REST-295 - vardiya ve iş gününün tek-yazar kuralı. Sorulan soru "yetkisi var mı" değil,
/// "şu anda bu kaydı kim yazıyor"dur: iki otorite aynı kasa oturumunu kapatabilseydi, kasa farkı
/// iki farklı ExpectedCash hesabıyla iki kez yazılırdı.
/// </summary>
public class BranchOwnedWriteAuthority_Tests : SharedIntegrationTestBase
{
    private readonly BusinessDayManager _businessDayManager;
    private readonly CashSessionManager _cashSessionManager;
    private readonly IWriteAuthorityContext _writeAuthorityContext;
    private readonly IRepository<BusinessDay, Guid> _businessDayRepository;
    private readonly IRepository<CashSession, Guid> _cashSessionRepository;

    private static readonly DateTime Now = new(2026, 9, 5, 10, 0, 0, DateTimeKind.Utc);

    public BranchOwnedWriteAuthority_Tests()
    {
        _businessDayManager = GetRequiredService<BusinessDayManager>();
        _cashSessionManager = GetRequiredService<CashSessionManager>();
        _writeAuthorityContext = GetRequiredService<IWriteAuthorityContext>();
        _businessDayRepository = GetRequiredService<IRepository<BusinessDay, Guid>>();
        _cashSessionRepository = GetRequiredService<IRepository<CashSession, Guid>>();
    }

    /* ========================================
     * OTORİTE MATRİSİ
     * ======================================== */

    [Theory]
    [InlineData(typeof(BusinessDay))]
    [InlineData(typeof(CashSession))]
    public void Shift_And_Day_Aggregates_Should_Be_Branch_Owned(Type aggregateType)
    {
        AggregateAuthorityPolicy.GetDefaultAuthority(aggregateType)
            .ShouldBe(WriteAuthorityKind.Branch);
    }

    /* ========================================
     * İŞ GÜNÜ
     * ======================================== */

    /// <summary>
    /// Offline öncesi açılmış (ve buluttan açılan) günler sahipsizdir; bulut onlara yazmaya
    /// devam edebilmelidir. Geriye uyumluluk kriteri budur.
    /// </summary>
    [Fact]
    public async Task Day_Opened_By_Cloud_Should_Stay_Unowned_And_Closable_By_Cloud()
    {
        var branchId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            var day = await _businessDayManager.OpenDayAsync(branchId, Guid.NewGuid(), Now);

            day.OwnerOrganizationUnitId.ShouldBeNull();
            day.OwnershipVersion.ShouldBe(0);

            var closed = await _businessDayManager.CloseDayAsync(branchId, Guid.NewGuid(), Now);
            closed.Status.ShouldBe(BusinessDayStatus.Closed);
        });
    }

    [Fact]
    public async Task Day_Opened_By_Branch_Should_Be_Owned_By_That_Branch()
    {
        var branchId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            using (_writeAuthorityContext.Change(WriteAuthority.Branch(branchId)))
            {
                var day = await _businessDayManager.OpenDayAsync(branchId, Guid.NewGuid(), Now);

                day.OwnerOrganizationUnitId.ShouldBe(branchId);
                day.OwnershipAcquiredAt.ShouldBe(Now);
                day.OwnershipVersion.ShouldBe(1);
            }
        });
    }

    [Fact]
    public async Task Cloud_Should_Not_Close_A_Branch_Owned_Day()
    {
        var branchId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            using (_writeAuthorityContext.Change(WriteAuthority.Branch(branchId)))
            {
                await _businessDayManager.OpenDayAsync(branchId, Guid.NewGuid(), Now);
            }

            // Bulut otoritesi (varsayılan) aynı günü kapatmaya çalışıyor.
            var exception = await Assert.ThrowsAsync<BusinessException>(() =>
                _businessDayManager.CloseDayAsync(branchId, Guid.NewGuid(), Now));

            exception.Code.ShouldBe(SharedErrorCodes.WriteAuthorityMismatch);

            var day = await _businessDayManager.GetOpenDayAsync(branchId);
            day.ShouldNotBeNull();
            day!.Status.ShouldBe(BusinessDayStatus.Open);
        });
    }

    [Fact]
    public async Task A_Branch_Should_Not_Close_Another_Branchs_Day()
    {
        var ownerBranchId = Guid.NewGuid();
        var otherBranchId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            using (_writeAuthorityContext.Change(WriteAuthority.Branch(ownerBranchId)))
            {
                await _businessDayManager.OpenDayAsync(ownerBranchId, Guid.NewGuid(), Now);
            }

            using (_writeAuthorityContext.Change(WriteAuthority.Branch(otherBranchId)))
            {
                var exception = await Assert.ThrowsAsync<BusinessException>(() =>
                    _businessDayManager.CloseDayAsync(ownerBranchId, Guid.NewGuid(), Now));

                exception.Code.ShouldBe(SharedErrorCodes.WriteAuthorityMismatch);
            }
        });
    }

    /// <summary>Şube, BAŞKA bir şubenin adına gün açamaz - sahiplik alınırken de kontrol edilir.</summary>
    [Fact]
    public async Task A_Branch_Should_Not_Open_A_Day_For_Another_Branch()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            using (_writeAuthorityContext.Change(WriteAuthority.Branch(Guid.NewGuid())))
            {
                var exception = await Assert.ThrowsAsync<BusinessException>(() =>
                    _businessDayManager.OpenDayAsync(Guid.NewGuid(), Guid.NewGuid(), Now));

                exception.Code.ShouldBe(SharedErrorCodes.WriteAuthorityMismatch);
            }
        });
    }

    /* ========================================
     * KASA OTURUMU
     * ======================================== */

    [Fact]
    public async Task Cloud_Should_Not_Close_A_Branch_Owned_Cash_Session_Without_Side_Effect()
    {
        var branchId = Guid.NewGuid();
        var cashierId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            CashSession session;
            using (_writeAuthorityContext.Change(WriteAuthority.Branch(branchId)))
            {
                session = await _cashSessionManager.OpenSessionAsync(
                    branchId, cashierId, openingFloat: 100m, openedByUserId: cashierId, now: Now);
            }

            session.OwnerOrganizationUnitId.ShouldBe(branchId);

            var exception = await Assert.ThrowsAsync<BusinessException>(() =>
                _cashSessionManager.CloseSessionAsync(
                    session.Id, countedCash: 250m, expectedCash: 240m, closedByUserId: cashierId, now: Now));

            exception.Code.ShouldBe(SharedErrorCodes.WriteAuthorityMismatch);

            // Yan etki yok: oturum hâlâ açık ve kasa farkı yazılmamış.
            var reloaded = await _cashSessionRepository.GetAsync(session.Id);
            reloaded.Status.ShouldBe(CashSessionStatus.Open);
            reloaded.Difference.ShouldBeNull();
            reloaded.CountedCash.ShouldBeNull();
        });
    }

    /// <summary>
    /// Nakit hareketi ayrı bir satır olsa da oturumun bakiyesini değiştirir; sahiplik kontrolü
    /// oturum üzerinden yapılmazsa bulut, şubenin kasasına para giriş/çıkışı yazabilirdi.
    /// </summary>
    [Fact]
    public async Task Cloud_Should_Not_Add_Movement_To_A_Branch_Owned_Cash_Session()
    {
        var branchId = Guid.NewGuid();
        var cashierId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            CashSession session;
            using (_writeAuthorityContext.Change(WriteAuthority.Branch(branchId)))
            {
                session = await _cashSessionManager.OpenSessionAsync(
                    branchId, cashierId, openingFloat: 100m, openedByUserId: cashierId, now: Now);
            }

            var exception = await Assert.ThrowsAsync<BusinessException>(() =>
                _cashSessionManager.AddMovementAsync(
                    session.Id, CashMovementType.CashWithdrawal, 50m, "Bulut denemesi"));

            exception.Code.ShouldBe(SharedErrorCodes.WriteAuthorityMismatch);

            var (cashIn, cashOut) = await _cashSessionManager.GetMovementTotalsAsync(session.Id);
            cashIn.ShouldBe(0m);
            cashOut.ShouldBe(0m);
        });
    }

    [Fact]
    public async Task Owning_Branch_Should_Close_Its_Own_Cash_Session()
    {
        var branchId = Guid.NewGuid();
        var cashierId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            using (_writeAuthorityContext.Change(WriteAuthority.Branch(branchId)))
            {
                var session = await _cashSessionManager.OpenSessionAsync(
                    branchId, cashierId, openingFloat: 100m, openedByUserId: cashierId, now: Now);

                var closed = await _cashSessionManager.CloseSessionAsync(
                    session.Id, countedCash: 250m, expectedCash: 240m, closedByUserId: cashierId, now: Now);

                closed.Status.ShouldBe(CashSessionStatus.Closed);
                closed.Difference.ShouldBe(10m);
            }
        });
    }

    /* ========================================
     * FENCING VE SAHİPLİĞİN BIRAKILMASI
     * ======================================== */

    /// <summary>
    /// Gecikmiş replay komutu, sahiplik değiştikten sonra uygulanmamalıdır. Sürüm beklentisi
    /// taşıyan komut, eski sürümle geldiğinde reddedilir.
    /// </summary>
    [Fact]
    public async Task Stale_Replay_Command_Should_Be_Fenced_By_Ownership_Version()
    {
        var branchId = Guid.NewGuid();
        var cashierId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            CashSession session;
            using (_writeAuthorityContext.Change(WriteAuthority.Branch(branchId)))
            {
                session = await _cashSessionManager.OpenSessionAsync(
                    branchId, cashierId, openingFloat: 100m, openedByUserId: cashierId, now: Now);
            }

            // Sahiplik alındığında sürüm 1'e çıktı; sürüm 0 bekleyen komut geç kalmıştır.
            using (_writeAuthorityContext.Change(WriteAuthority.Branch(branchId, expectedOwnershipVersion: 0)))
            {
                var exception = await Assert.ThrowsAsync<BusinessException>(() =>
                    _cashSessionManager.CloseSessionAsync(
                        session.Id, countedCash: 250m, expectedCash: 240m, closedByUserId: cashierId, now: Now));

                exception.Code.ShouldBe(SharedErrorCodes.OwnershipVersionMismatch);
            }
        });
    }

    /// <summary>
    /// Sahiplik yalnızca kapanmış kayıtta bırakılabilir. Açık bir vardiyanın sahipliğini bırakmak,
    /// kutu hâlâ ona yazarken buluta yazma izni vermek demek olurdu.
    /// </summary>
    [Fact]
    public async Task Ownership_Should_Not_Be_Released_While_Session_Is_Open()
    {
        var branchId = Guid.NewGuid();
        var cashierId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            using (_writeAuthorityContext.Change(WriteAuthority.Branch(branchId)))
            {
                var session = await _cashSessionManager.OpenSessionAsync(
                    branchId, cashierId, openingFloat: 100m, openedByUserId: cashierId, now: Now);

                var exception = await Assert.ThrowsAsync<BusinessException>(() =>
                    _cashSessionManager.ReleaseOwnershipAfterSuccessfulSyncAsync(
                        session, branchId, expectedOwnershipVersion: 1, releasedAt: Now));

                exception.Code.ShouldBe(SharedErrorCodes.OwnershipReleaseRequiresClosedAggregate);
            }
        });
    }

    [Fact]
    public async Task Closed_And_Synchronized_Session_Should_Return_To_Cloud_Ownership()
    {
        var branchId = Guid.NewGuid();
        var cashierId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            CashSession session;
            using (_writeAuthorityContext.Change(WriteAuthority.Branch(branchId)))
            {
                session = await _cashSessionManager.OpenSessionAsync(
                    branchId, cashierId, openingFloat: 100m, openedByUserId: cashierId, now: Now);

                session = await _cashSessionManager.CloseSessionAsync(
                    session.Id, countedCash: 250m, expectedCash: 240m, closedByUserId: cashierId, now: Now);

                session = await _cashSessionManager.ReleaseOwnershipAfterSuccessfulSyncAsync(
                    session, branchId, expectedOwnershipVersion: 1, releasedAt: Now);
            }

            session.OwnerOrganizationUnitId.ShouldBeNull();
            session.OwnershipAcquiredAt.ShouldBeNull();
            session.OwnershipVersion.ShouldBe(2);
        });
    }

    /// <summary>Sahiplik bırakıldıktan sonra merkez düzeltme yapabilmelidir.</summary>
    [Fact]
    public async Task Cloud_Should_Write_Again_After_Ownership_Is_Released()
    {
        var branchId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            BusinessDay day;
            using (_writeAuthorityContext.Change(WriteAuthority.Branch(branchId)))
            {
                day = await _businessDayManager.OpenDayAsync(branchId, Guid.NewGuid(), Now);
                day = await _businessDayManager.CloseDayAsync(branchId, Guid.NewGuid(), Now);

                day = await _businessDayManager.ReleaseOwnershipAfterSuccessfulSyncAsync(
                    day, branchId, expectedOwnershipVersion: 1, releasedAt: Now);
            }

            // Sahipsiz kalan gün artık bulut otoritesinin yazma alanındadır.
            var guard = GetRequiredService<BranchOwnedWriteGuard>();
            Should.NotThrow(() => guard.EnsureCanWrite(day, day.Id));
        });
    }
}
