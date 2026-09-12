using Restaurant.Shared.Entities;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using Shouldly;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Shared.Tests.DomainServices;

/// <summary>
/// bkz. REST-319 - şube kutu geçişi (cutover) kilidi.
///
/// <para>
/// Kilidin derdi tek cümle: <b>paket hazırlanırken şubeye hiçbir şey yazılmamalı.</b> Baseline
/// alındıktan sonra düşen bir sipariş ya da kasa hareketi, final delta ile kapatılamazsa
/// buluttaki ve kutudaki gerçeklik kalıcı olarak ayrışır — ve bu ayrışma para farkı olarak
/// ortaya çıkar.
/// </para>
///
/// <para>
/// Kilit <c>IsStockFrozen</c>'dan AYRIDIR: stok dondurma sayım sürerken satışın devam etmesine
/// izin verir, cutover ise vermez. Bu testlerin yarısı tam olarak bu ayrımı koruyor.
/// </para>
/// </summary>
public class BranchCutoverLock_Tests : SharedIntegrationTestBase
{
    private readonly BranchOperationStateManager _manager;
    private readonly IRepository<BranchOperationState, Guid> _repository;

    public BranchCutoverLock_Tests()
    {
        _manager = GetRequiredService<BranchOperationStateManager>();
        _repository = GetRequiredService<IRepository<BranchOperationState, Guid>>();
    }

    /* ========================================
     * KİLİDİN KONMASI ve KALDIRILMASI
     * ======================================== */

    [Fact]
    public async Task Should_Lock_Branch_That_Has_No_Existing_State()
    {
        var ouId = Guid.NewGuid();
        var boxId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        await WithUnitOfWorkAsync(() => _manager.LockForCutoverAsync(ouId, boxId, userId));

        await WithUnitOfWorkAsync(async () =>
        {
            var state = await _repository.GetAsync(ouId);

            state.IsCutoverLocked.ShouldBeTrue();
            state.CutoverBranchBoxId.ShouldBe(boxId);
            state.CutoverLockedByUserId.ShouldBe(userId);
            state.CutoverLockedAt.ShouldNotBeNull();

            // Cutover stok dondurma DEĞİLDİR; iki kavram birbirine karışmamalı.
            state.IsStockFrozen.ShouldBeFalse();
        });
    }

    /// <summary>
    /// Paket üretimi yeniden denenebilir bir işlemdir; her denemede kilidi reddetmek yarıda
    /// kalmış bir geçişi kurtarılamaz hâle getirirdi.
    /// </summary>
    [Fact]
    public async Task Locking_Twice_For_The_Same_Box_Should_Be_Idempotent()
    {
        var ouId = Guid.NewGuid();
        var boxId = Guid.NewGuid();

        await WithUnitOfWorkAsync(() => _manager.LockForCutoverAsync(ouId, boxId, Guid.NewGuid()));
        await WithUnitOfWorkAsync(() => _manager.LockForCutoverAsync(ouId, boxId, Guid.NewGuid()));

        await WithUnitOfWorkAsync(async () =>
            (await _repository.GetAsync(ouId)).IsCutoverLocked.ShouldBeTrue());
    }

    [Fact]
    public async Task Another_Box_Should_Not_Be_Able_To_Take_Or_Release_The_Lock()
    {
        var ouId = Guid.NewGuid();
        var ownerBoxId = Guid.NewGuid();
        var otherBoxId = Guid.NewGuid();

        await WithUnitOfWorkAsync(() => _manager.LockForCutoverAsync(ouId, ownerBoxId, Guid.NewGuid()));

        await WithUnitOfWorkAsync(async () =>
        {
            (await Should.ThrowAsync<BusinessException>(
                () => _manager.LockForCutoverAsync(ouId, otherBoxId, Guid.NewGuid())))
                .Code.ShouldBe(SharedErrorCodes.BranchCutoverLockedByAnotherBox);

            (await Should.ThrowAsync<BusinessException>(
                () => _manager.ReleaseCutoverLockAsync(ouId, otherBoxId)))
                .Code.ShouldBe(SharedErrorCodes.BranchCutoverLockedByAnotherBox);
        });
    }

    [Fact]
    public async Task Releasing_The_Lock_Should_Reopen_Writes()
    {
        var ouId = Guid.NewGuid();
        var boxId = Guid.NewGuid();

        await WithUnitOfWorkAsync(() => _manager.LockForCutoverAsync(ouId, boxId, Guid.NewGuid()));
        await WithUnitOfWorkAsync(() => _manager.ReleaseCutoverLockAsync(ouId, boxId));

        await WithUnitOfWorkAsync(async () =>
        {
            (await _manager.IsCutoverLockedAsync(ouId)).ShouldBeFalse();

            // Kilit kalktıktan sonra yazma yolları yeniden açılmalı.
            await Should.NotThrowAsync(() => _manager.EnsureBranchWritesAllowedAsync(ouId));
            await Should.NotThrowAsync(() => _manager.EnsureStockOperationsAllowedAsync(ouId));
        });
    }

    /* ========================================
     * KİLİDİN KAPSAMI
     * ======================================== */

    /// <summary>
    /// Kilidin asıl işi: şubeye ait HER yazmayı kapatmak. Stok işlemleri de buna dâhildir —
    /// cutover'ı yalnız <c>EnsureBranchWritesAllowedAsync</c>'e bağlamak, stok yolunu açık
    /// bırakırdı.
    /// </summary>
    [Fact]
    public async Task Cutover_Lock_Should_Block_Both_Branch_Writes_And_Stock_Operations()
    {
        var ouId = Guid.NewGuid();
        var boxId = Guid.NewGuid();

        await WithUnitOfWorkAsync(() => _manager.LockForCutoverAsync(ouId, boxId, Guid.NewGuid()));

        await WithUnitOfWorkAsync(async () =>
        {
            (await Should.ThrowAsync<BusinessException>(
                () => _manager.EnsureBranchWritesAllowedAsync(ouId)))
                .Code.ShouldBe(SharedErrorCodes.BranchCutoverLocked);

            (await Should.ThrowAsync<BusinessException>(
                () => _manager.EnsureStockOperationsAllowedAsync(ouId)))
                .Code.ShouldBe(SharedErrorCodes.BranchCutoverLocked);
        });
    }

    /// <summary>
    /// Ters yön: stok dondurma cutover DEĞİLDİR. Sayım sürerken satış devam eder; bu ayrımın
    /// kaybolması, her sayımın şubeyi tamamen durdurması demek olurdu.
    /// </summary>
    [Fact]
    public async Task Stock_Freeze_Should_Not_Block_Non_Stock_Branch_Writes()
    {
        var ouId = Guid.NewGuid();

        await WithUnitOfWorkAsync(() =>
            _manager.FreezeAsync(ouId, BranchFreezeReason.StockCount, referenceId: null, Guid.NewGuid()));

        await WithUnitOfWorkAsync(async () =>
        {
            // Stok yolu kapalı...
            (await Should.ThrowAsync<BusinessException>(
                () => _manager.EnsureStockOperationsAllowedAsync(ouId)))
                .Code.ShouldBe(SharedErrorCodes.BranchStockFrozen);

            // ...ama şubeye yazmak (kasa hareketi, sipariş notu) hâlâ serbest.
            await Should.NotThrowAsync(() => _manager.EnsureBranchWritesAllowedAsync(ouId));
        });
    }

    /// <summary>
    /// İki kilit aynı anda bulunabilir. Cutover daha kapsayıcı olduğu için "neden yazamıyorum"
    /// sorusunun cevabı o olmalı; aksi hâlde kullanıcı sayımı bitirip yine yazamadığını görürdü.
    /// </summary>
    [Fact]
    public async Task Cutover_Should_Win_Over_Stock_Freeze_In_The_Reported_Reason()
    {
        var ouId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.FreezeAsync(ouId, BranchFreezeReason.StockCount, referenceId: null, Guid.NewGuid());
            await _manager.LockForCutoverAsync(ouId, Guid.NewGuid(), Guid.NewGuid());
        });

        await WithUnitOfWorkAsync(async () =>
            (await Should.ThrowAsync<BusinessException>(
                () => _manager.EnsureStockOperationsAllowedAsync(ouId)))
                .Code.ShouldBe(SharedErrorCodes.BranchCutoverLocked));
    }

    /// <summary>Kilitsiz şubede hiçbir yol kapanmaz - varsayılan davranış değişmedi.</summary>
    [Fact]
    public async Task Unlocked_Branch_Should_Allow_Writes()
    {
        var ouId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await Should.NotThrowAsync(() => _manager.EnsureBranchWritesAllowedAsync(ouId));
            (await _manager.IsCutoverLockedAsync(ouId)).ShouldBeFalse();
        });
    }

    /* ========================================
     * KİLİT FİİLEN TUTUYOR MU
     * ======================================== */

    /// <summary>
    /// Guard'ın kendisini test etmek yetmez: kilit, gerçek yazma yollarında da tutmalı. Kasa
    /// oturumu AÇMAK yeni bir aggregate doğurur ve <c>AcquireIfBranchAuthorityAsync</c>'ten geçer;
    /// bu yol açık kalsaydı cutover sırasında paketin kapsamadığı bir oturum doğardı.
    /// </summary>
    [Fact]
    public async Task Cutover_Lock_Should_Block_Opening_A_Cash_Session()
    {
        var ouId = Guid.NewGuid();
        var cashierId = Guid.NewGuid();
        var sessionManager = GetRequiredService<CashSessionManager>();

        await WithUnitOfWorkAsync(() => _manager.LockForCutoverAsync(ouId, Guid.NewGuid(), Guid.NewGuid()));

        await WithUnitOfWorkAsync(async () =>
            (await Should.ThrowAsync<BusinessException>(
                () => sessionManager.OpenSessionAsync(ouId, cashierId, 100m, cashierId, DateTime.UtcNow)))
                .Code.ShouldBe(SharedErrorCodes.BranchCutoverLocked));
    }

    /// <summary>
    /// Açık bir kasa oturumunu KAPATMAK da yazmadır. Cutover'ın önkoşulu zaten "açık kasa yok"
    /// olduğu için bu yol pratikte tetiklenmemeli; yine de kapalı olmalı, çünkü kilit konduktan
    /// sonra keşfedilen açık bir oturum sessizce kapatılıp paketi bozmamalı.
    /// </summary>
    [Fact]
    public async Task Cutover_Lock_Should_Block_Closing_An_Open_Cash_Session()
    {
        var ouId = Guid.NewGuid();
        var cashierId = Guid.NewGuid();
        var sessionManager = GetRequiredService<CashSessionManager>();
        Guid sessionId = default;

        await WithUnitOfWorkAsync(async () =>
        {
            var session = await sessionManager.OpenSessionAsync(
                ouId, cashierId, 100m, cashierId, DateTime.UtcNow);
            sessionId = session.Id;
        });

        await WithUnitOfWorkAsync(() => _manager.LockForCutoverAsync(ouId, Guid.NewGuid(), Guid.NewGuid()));

        await WithUnitOfWorkAsync(async () =>
            (await Should.ThrowAsync<BusinessException>(
                () => sessionManager.CloseSessionAsync(
                    sessionId, 100m, 100m, cashierId, DateTime.UtcNow)))
                .Code.ShouldBe(SharedErrorCodes.BranchCutoverLocked));
    }

    /// <summary>İş günü açmak da aynı kapıdan geçer.</summary>
    [Fact]
    public async Task Cutover_Lock_Should_Block_Opening_A_Business_Day()
    {
        var ouId = Guid.NewGuid();
        var dayManager = GetRequiredService<BusinessDayManager>();

        await WithUnitOfWorkAsync(() => _manager.LockForCutoverAsync(ouId, Guid.NewGuid(), Guid.NewGuid()));

        await WithUnitOfWorkAsync(async () =>
            (await Should.ThrowAsync<BusinessException>(
                () => dayManager.OpenDayAsync(ouId, Guid.NewGuid(), DateTime.UtcNow)))
                .Code.ShouldBe(SharedErrorCodes.BranchCutoverLocked));
    }
}
