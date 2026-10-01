using Restaurant.Shared.Authority;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Organizations;
using Restaurant.Shared.Sync;
using Shouldly;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Shared.Tests.DomainServices;

/// <summary>
/// bkz. REST-321 - şubede tek yazar garantisi ve acil iptal sonrası kurtarma.
///
/// <para>
/// Bu testlerin koruduğu asıl şey, kuralın <b>yazma otoritesine</b> bağlı olmasıdır. "Bulut
/// kaynaklı yazmayı reddet" diye kurulsaydı replay de reddedilirdi — replay bulutta koşar — ve
/// çevrimdışı satış buluta hiç giremezdi (kabul kriteri 4). Aynı seçim, başlangıç paketiyle
/// KOPYALANAN <see cref="BranchOperationState"/> satırının kutuyu kendi veritabanında kilitli
/// bırakmasını da engelliyor.
/// </para>
/// </summary>
public class BranchSingleWriter_Tests : SharedIntegrationTestBase
{
    private readonly BranchOperationStateManager _manager;
    private readonly IRepository<BranchOperationState, Guid> _repository;
    private readonly IWriteAuthorityContext _writeAuthorityContext;

    public BranchSingleWriter_Tests()
    {
        _manager = GetRequiredService<BranchOperationStateManager>();
        _repository = GetRequiredService<IRepository<BranchOperationState, Guid>>();
        _writeAuthorityContext = GetRequiredService<IWriteAuthorityContext>();
    }

    /* ========================================
     * ŞUBENİN SAHİBİ
     * ======================================== */

    /// <summary>Kabul kriteri 3.</summary>
    [Fact]
    public async Task Cloud_Write_Should_Be_Rejected_When_Authority_Is_Held_By_Box()
    {
        var ouId = Guid.NewGuid();
        var boxId = Guid.NewGuid();

        await WithUnitOfWorkAsync(() => _manager.AssignBranchAuthorityAsync(ouId, boxId));

        var exception = await WithUnitOfWorkAsync(() => Should.ThrowAsync<BusinessException>(
            () => _manager.EnsureBranchWritesAllowedAsync(ouId)));

        exception.Code.ShouldBe(SharedErrorCodes.BranchAuthorityHeldByBox);
    }

    /// <summary>
    /// Kabul kriteri 4: kutunun gönderdiği satışlar reddedilmeden işlenmeye devam eder. Replay
    /// bulutta koşar ama <see cref="WriteAuthorityKind.Branch"/> bağlamındadır.
    /// </summary>
    [Fact]
    public async Task Branch_Authority_Write_Should_Be_Allowed_When_Authority_Is_Held_By_Box()
    {
        var ouId = Guid.NewGuid();
        var boxId = Guid.NewGuid();

        await WithUnitOfWorkAsync(() => _manager.AssignBranchAuthorityAsync(ouId, boxId));

        await WithUnitOfWorkAsync(async () =>
        {
            using (_writeAuthorityContext.Change(WriteAuthority.Branch(ouId)))
            {
                await _manager.EnsureBranchWritesAllowedAsync(ouId);
                await _manager.EnsureStockOperationsAllowedAsync(ouId);
            }
        });
    }

    /// <summary>
    /// Paket kilit KONDUKTAN sonra üretildiği için kutuya giden kopyada <c>CutoverLockedAt</c>
    /// doludur ve kutuda kilidi kaldıran hiçbir akış yoktur. Kilit her otorite için uygulansaydı
    /// aktive edilen kutu kendi veritabanında satış yapamazdı.
    /// </summary>
    [Fact]
    public async Task Cutover_Lock_Should_Not_Block_Branch_Authority_Writes()
    {
        var ouId = Guid.NewGuid();
        var boxId = Guid.NewGuid();

        await WithUnitOfWorkAsync(() => _manager.LockForCutoverAsync(ouId, boxId, Guid.NewGuid()));

        await WithUnitOfWorkAsync(async () =>
        {
            using (_writeAuthorityContext.Change(WriteAuthority.Branch(ouId)))
            {
                await _manager.EnsureBranchWritesAllowedAsync(ouId);
            }
        });

        // Bulut tarafında kilit hâlâ geçerli: iki davranış birbirinin yerine geçmez.
        var exception = await WithUnitOfWorkAsync(() => Should.ThrowAsync<BusinessException>(
            () => _manager.EnsureBranchWritesAllowedAsync(ouId)));

        exception.Code.ShouldBe(SharedErrorCodes.BranchCutoverLocked);
    }

    /// <summary>
    /// Başlangıç paketi uygulanırken yazılanlar komut değil, hazır satırlardır; taşıyacakları
    /// bir otorite yoktur (bkz. <see cref="BootstrapImportScope"/>).
    /// </summary>
    [Fact]
    public async Task Bootstrap_Import_Should_Not_Be_Blocked()
    {
        var ouId = Guid.NewGuid();

        await WithUnitOfWorkAsync(() => _manager.AssignBranchAuthorityAsync(ouId, Guid.NewGuid()));

        await WithUnitOfWorkAsync(async () =>
        {
            using (BootstrapImportScope.Begin())
            {
                await _manager.EnsureBranchWritesAllowedAsync(ouId);
            }
        });
    }

    /// <summary>Sahipsiz şubede kural hiçbir şeyi değiştirmez; kimse bu yüzden kilitlenmez.</summary>
    [Fact]
    public async Task Cloud_Write_Should_Be_Allowed_When_No_Box_Holds_Authority()
    {
        var ouId = Guid.NewGuid();

        await WithUnitOfWorkAsync(() => _manager.EnsureBranchWritesAllowedAsync(ouId));
    }

    /* ========================================
     * KURTARMA
     * ======================================== */

    /// <summary>
    /// Kabul kriteri 5: acil iptal şubeyi <c>RecoveryRequired</c> yapar ve bulut yazmasını
    /// AÇMAZ. Kutu bir süre daha satıyor olabilir.
    /// </summary>
    [Fact]
    public async Task Requiring_Recovery_Should_Release_Authority_But_Keep_Cloud_Writes_Closed()
    {
        var ouId = Guid.NewGuid();
        var boxId = Guid.NewGuid();

        await WithUnitOfWorkAsync(() => _manager.AssignBranchAuthorityAsync(ouId, boxId));
        await WithUnitOfWorkAsync(() => _manager.RequireRecoveryAsync(ouId, "kutu çalındı"));

        await WithUnitOfWorkAsync(async () =>
        {
            var state = await _repository.GetAsync(ouId);

            state.ActiveBranchBoxId.ShouldBeNull();
            state.IsRecoveryRequired.ShouldBeTrue();
            state.RecoveryReason.ShouldBe("kutu çalındı");
        });

        var exception = await WithUnitOfWorkAsync(() => Should.ThrowAsync<BusinessException>(
            () => _manager.EnsureBranchWritesAllowedAsync(ouId)));

        exception.Code.ShouldBe(SharedErrorCodes.BranchRecoveryRequired);
    }

    /// <summary>
    /// Kabul kriteri 7: acil iptalden sonra kutudan gelen askıdaki satışlar kabul edilir.
    /// Satış fiilen yapıldı; reddetmek kasayı ve stoku tutarsız bırakırdı.
    /// </summary>
    [Fact]
    public async Task Pending_Branch_Sales_Should_Still_Be_Accepted_While_Recovery_Is_Required()
    {
        var ouId = Guid.NewGuid();

        await WithUnitOfWorkAsync(() => _manager.AssignBranchAuthorityAsync(ouId, Guid.NewGuid()));
        await WithUnitOfWorkAsync(() => _manager.RequireRecoveryAsync(ouId, "acil"));

        await WithUnitOfWorkAsync(async () =>
        {
            using (_writeAuthorityContext.Change(WriteAuthority.Branch(ouId)))
            {
                await _manager.EnsureBranchWritesAllowedAsync(ouId);
            }
        });
    }

    /// <summary>Kabul kriteri 6: kurtarma tamamlanmadan ikinci kutu aktive edilemez.</summary>
    [Fact]
    public async Task Second_Box_Should_Not_Take_Authority_While_Recovery_Is_Required()
    {
        var ouId = Guid.NewGuid();

        await WithUnitOfWorkAsync(() => _manager.AssignBranchAuthorityAsync(ouId, Guid.NewGuid()));
        await WithUnitOfWorkAsync(() => _manager.RequireRecoveryAsync(ouId, "acil"));

        var exception = await WithUnitOfWorkAsync(() => Should.ThrowAsync<BusinessException>(
            () => _manager.AssignBranchAuthorityAsync(ouId, Guid.NewGuid())));

        exception.Code.ShouldBe(SharedErrorCodes.BranchRecoveryRequired);
    }

    [Fact]
    public async Task Completing_Recovery_Should_Reopen_Cloud_Writes()
    {
        var ouId = Guid.NewGuid();

        await WithUnitOfWorkAsync(() => _manager.AssignBranchAuthorityAsync(ouId, Guid.NewGuid()));
        await WithUnitOfWorkAsync(() => _manager.RequireRecoveryAsync(ouId, "acil"));
        await WithUnitOfWorkAsync(() => _manager.CompleteRecoveryAsync(ouId));

        await WithUnitOfWorkAsync(() => _manager.EnsureBranchWritesAllowedAsync(ouId));

        await WithUnitOfWorkAsync(() => _manager.AssignBranchAuthorityAsync(ouId, Guid.NewGuid()));
    }

    [Fact]
    public async Task Completing_Recovery_On_A_Branch_That_Does_Not_Await_It_Should_Be_Rejected()
    {
        var ouId = Guid.NewGuid();

        await WithUnitOfWorkAsync(() => _manager.AssignBranchAuthorityAsync(ouId, Guid.NewGuid()));

        var exception = await WithUnitOfWorkAsync(() => Should.ThrowAsync<BusinessException>(
            () => _manager.CompleteRecoveryAsync(ouId)));

        exception.Code.ShouldBe(SharedErrorCodes.BranchRecoveryNotRequired);
    }

    /// <summary>Gerekçe zorunludur; sır taşımayan ama insanın yazdığı tek alan odur.</summary>
    [Fact]
    public async Task Recovery_Reason_Should_Be_Required()
    {
        var ouId = Guid.NewGuid();

        await WithUnitOfWorkAsync(() => Should.ThrowAsync<ArgumentException>(
            () => _manager.RequireRecoveryAsync(ouId, "   ")));
    }
}
