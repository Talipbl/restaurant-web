using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using Restaurant.Devices.Services;
using Restaurant.Shared;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Organizations;
using Shouldly;
using System;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.SettingManagement;
using Xunit;

namespace Restaurant.Devices.Tests.DomainServices;

/// <summary>
/// bkz. REST-321 - aktivasyonun şubeye bıraktığı iz, acil iptal ve kurtarma.
///
/// <para>
/// Buradaki testlerin ortak derdi: <b>"kutu Active" ile "şubenin sahibi bu kutu" iki ayrı
/// kayıttır.</b> REST-319'da yalnız ilki vardı; şubenin sahibi hiçbir yerde tutulmadığı için
/// aynı şubeye buluttan da yazılabiliyor ve <c>Active</c> bir kutu sessizce normal yoldan iptal
/// edilebiliyordu — tam da müdahale anında iki yazarlı duruma yol açarak.
/// </para>
/// </summary>
public class BranchBoxManager_Recovery_Tests : DevicesIntegrationTestBase
{
    private readonly BranchBoxManager _manager;
    private readonly IRepository<BranchBox, Guid> _boxRepository;
    private readonly IRepository<BranchBoxLifecycleAuditLog, Guid> _auditRepository;
    private readonly IRepository<BranchOperationState, Guid> _stateRepository;
    private readonly BranchOperationStateManager _stateManager;
    private readonly ISettingManager _settingManager;

    public BranchBoxManager_Recovery_Tests()
    {
        _manager = GetRequiredService<BranchBoxManager>();
        _boxRepository = GetRequiredService<IRepository<BranchBox, Guid>>();
        _auditRepository = GetRequiredService<IRepository<BranchBoxLifecycleAuditLog, Guid>>();
        _stateRepository = GetRequiredService<IRepository<BranchOperationState, Guid>>();
        _stateManager = GetRequiredService<BranchOperationStateManager>();
        _settingManager = GetRequiredService<ISettingManager>();
    }

    /* ========================================
     * AKTİVASYON ŞUBEYE SAHİP YAZAR
     * ======================================== */

    [Fact]
    public async Task Activation_Should_Record_The_Branch_Owner()
    {
        await RequireBootstrapAsync();

        var ouId = Guid.NewGuid();
        Guid boxId = default;

        await WithUnitOfWorkAsync(async () =>
        {
            var box = await ReadyBoxAsync(ouId);
            boxId = box.Id;

            await _manager.ActivateAsync(box.Id);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var state = await _stateRepository.GetAsync(ouId);

            state.ActiveBranchBoxId.ShouldBe(boxId);
            state.BranchAuthorityActivatedAt.ShouldNotBeNull();
            state.IsCutoverLocked.ShouldBeFalse();
        });
    }

    /// <summary>Kabul kriteri 6: kurtarma tamamlanmadan ikinci bir kutu aktive edilemez.</summary>
    [Fact]
    public async Task Second_Box_Should_Not_Be_Activated_While_Recovery_Is_Required()
    {
        await RequireBootstrapAsync();

        var ouId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            var first = await ReadyBoxAsync(ouId);
            await _manager.ActivateAsync(first.Id);
            await _manager.EmergencyRevokeAsync(first.Id, "kutu çalındı");
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var second = await ReadyBoxAsync(ouId);

            var exception = await Should.ThrowAsync<BusinessException>(
                () => _manager.ActivateAsync(second.Id));

            exception.Code.ShouldBe(SharedErrorCodes.BranchRecoveryRequired);
        });
    }

    /* ========================================
     * NORMAL İPTAL ve ACİL İPTAL
     * ======================================== */

    /// <summary>Kabul kriteri 5'in ilk yarısı.</summary>
    [Fact]
    public async Task Active_Box_Should_Not_Be_Revoked_Through_The_Normal_Path()
    {
        await RequireBootstrapAsync();

        await WithUnitOfWorkAsync(async () =>
        {
            var box = await ReadyBoxAsync(Guid.NewGuid());
            await _manager.ActivateAsync(box.Id);

            var exception = await Should.ThrowAsync<BusinessException>(
                () => _manager.RevokeAsync(box.Id, "kutu çalındı"));

            exception.Code.ShouldBe(DevicesErrorCodes.BranchBoxActiveRequiresEmergencyRevoke);

            (await _boxRepository.GetAsync(box.Id)).Status.ShouldBe(BranchBoxStatus.Active);
        });
    }

    /// <summary>Kabul kriteri 5'in ikinci yarısı: şube kurtarma bekler, bulut yazması açılmaz.</summary>
    [Fact]
    public async Task Emergency_Revoke_Should_Put_The_Branch_Into_Recovery()
    {
        await RequireBootstrapAsync();

        var ouId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            var box = await ReadyBoxAsync(ouId);
            await _manager.ActivateAsync(box.Id);

            var revoked = await _manager.EmergencyRevokeAsync(box.Id, "kutu çalındı");

            revoked.Status.ShouldBe(BranchBoxStatus.Revoked);
            revoked.IsEmergencyRevoked.ShouldBeTrue();
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var state = await _stateRepository.GetAsync(ouId);

            state.ActiveBranchBoxId.ShouldBeNull();
            state.IsRecoveryRequired.ShouldBeTrue();
            state.RecoveryReason.ShouldBe("kutu çalındı");
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Should.ThrowAsync<BusinessException>(
                () => _stateManager.EnsureBranchWritesAllowedAsync(ouId));

            exception.Code.ShouldBe(SharedErrorCodes.BranchRecoveryRequired);
        });
    }

    [Fact]
    public async Task Completing_Recovery_Should_Reopen_The_Branch()
    {
        await RequireBootstrapAsync();

        var ouId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            var box = await ReadyBoxAsync(ouId);
            await _manager.ActivateAsync(box.Id);
            await _manager.EmergencyRevokeAsync(box.Id, "kutu çalındı");
            await _manager.CompleteRecoveryAsync(box.Id, "kutu fiziksel olarak alındı, satışlar geldi");
        });

        await WithUnitOfWorkAsync(() => _stateManager.EnsureBranchWritesAllowedAsync(ouId));
    }

    /// <summary>Kabul kriteri 2: gerekçesiz iptal reddedilir.</summary>
    [Fact]
    public async Task Revoke_Without_A_Reason_Should_Be_Rejected()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var box = await _manager.CreateAsync(Guid.NewGuid(), "Kutu");

            var exception = await Should.ThrowAsync<BusinessException>(
                () => _manager.RevokeAsync(box.Id, "   "));

            exception.Code.ShouldBe(DevicesErrorCodes.BranchBoxReasonRequired);
        });
    }

    /* ========================================
     * DENETİM İZİ (kabul kriteri 8)
     * ======================================== */

    /// <summary>
    /// <b>Testin kurgusu önemli:</b> denetim satırı kendi iş biriminde yazılıyor, ama okumayı
    /// AYNI iş biriminde yapmak eski değeri verirdi (dış <c>DbContext</c>'in change tracker'ı
    /// güncellenmez, bkz. CLAUDE.md). Bu yüzden yaz → iş birimini bitir → yeni iş biriminde oku.
    /// </summary>
    [Fact]
    public async Task Rejected_Activation_Should_Leave_An_Audit_Trail()
    {
        await RequireBootstrapAsync();

        Guid boxId = default;

        await WithUnitOfWorkAsync(async () =>
        {
            // Enrolled durumunda: aktivasyon için henüz Ready değil.
            var (box, _) = await EnrollNewBoxAsync(Guid.NewGuid());
            boxId = box.Id;

            var exception = await Should.ThrowAsync<BusinessException>(
                () => _manager.ActivateAsync(box.Id));

            exception.Code.ShouldBe(DevicesErrorCodes.BranchBoxNotReadyForActivation);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var logs = await _auditRepository.GetListAsync(x => x.BranchBoxId == boxId);

            var rejection = logs.ShouldHaveSingleItem();
            rejection.Operation.ShouldBe(BranchBoxLifecycleOperation.Activate);
            rejection.IsSuccessful.ShouldBeFalse();
            rejection.FailureCode.ShouldBe(DevicesErrorCodes.BranchBoxNotReadyForActivation);
        });
    }

    [Fact]
    public async Task Emergency_Revoke_Should_Leave_An_Audit_Trail_With_The_Reason()
    {
        await RequireBootstrapAsync();

        Guid boxId = default;

        await WithUnitOfWorkAsync(async () =>
        {
            var box = await ReadyBoxAsync(Guid.NewGuid());
            boxId = box.Id;

            await _manager.ActivateAsync(box.Id);
            await _manager.EmergencyRevokeAsync(box.Id, "kutu çalındı");
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var logs = await _auditRepository.GetListAsync(x => x.BranchBoxId == boxId);

            logs.Count.ShouldBe(2);

            var emergency = logs.Single(x => x.Operation == BranchBoxLifecycleOperation.EmergencyRevoke);
            emergency.IsSuccessful.ShouldBeTrue();
            emergency.Reason.ShouldBe("kutu çalındı");
            emergency.FailureCode.ShouldBeNull();

            // İzde sır bulunmaz: ne enrollment token'ı ne kimlik sırrı ne de hash'i.
            logs.ShouldAllBe(x => x.Reason == null || !x.Reason.Contains("="));
        });
    }

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    private async Task RequireBootstrapAsync()
    {
        await _settingManager.SetForCurrentTenantAsync(
            DevicesSettings.RequireBootstrapBeforeActivation, "true");
    }

    private async Task<(BranchBox Box, string Credential)> EnrollNewBoxAsync(Guid organizationUnitId)
    {
        var box = await _manager.CreateAsync(organizationUnitId, "Kutu");
        var token = await _manager.IssueEnrollmentTokenAsync(box.Id);

        return await _manager.EnrollAsync(box.Id, token);
    }

    /// <summary>Aktivasyona hazır kutu: <c>Enrolled → Syncing → Ready</c>.</summary>
    private async Task<BranchBox> ReadyBoxAsync(Guid organizationUnitId)
    {
        var (box, _) = await EnrollNewBoxAsync(organizationUnitId);

        await _manager.BeginBootstrapAsync(box.Id);

        return await _manager.MarkBootstrapReadyAsync(box.Id);
    }
}
