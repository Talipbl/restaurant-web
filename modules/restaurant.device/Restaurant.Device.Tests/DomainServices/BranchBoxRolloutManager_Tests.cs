using Restaurant.Devices.Entities;
using Restaurant.Devices.Rollout;
using Restaurant.Shared.Organizations;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Restaurant.Devices.Tests.DomainServices;

/// <summary>
/// bkz. REST-331 - rollout kuralları gerçek veritabanıyla: halka halka hedefleme, kapsam,
/// doğrudan atamanın önceliği, eşikte otomatik durdurma ve geri çekme.
/// </summary>
public class BranchBoxRolloutManager_Tests : DevicesIntegrationTestBase
{
    private readonly BranchBoxRolloutManager _manager;
    private readonly IRepository<BranchBox, Guid> _boxRepository;
    private readonly IRepository<BranchBoxDesiredState, Guid> _stateRepository;
    private readonly IRepository<BranchBoxRolloutAuditLog, Guid> _auditRepository;
    private readonly IDataFilter _dataFilter;

    public BranchBoxRolloutManager_Tests()
    {
        _manager = GetRequiredService<BranchBoxRolloutManager>();
        _boxRepository = GetRequiredService<IRepository<BranchBox, Guid>>();
        _stateRepository = GetRequiredService<IRepository<BranchBoxDesiredState, Guid>>();
        _auditRepository = GetRequiredService<IRepository<BranchBoxRolloutAuditLog, Guid>>();
        _dataFilter = GetRequiredService<IDataFilter>();
    }

    [Fact]
    public async Task Start_Should_Target_Only_Canary_Ring_And_Skip_Unfit_Boxes()
    {
        var tenant = Guid.NewGuid();
        var canary = await CreateBoxAsync(tenant, "1.0.0", BranchBoxRing.Canary);
        var general = await CreateBoxAsync(tenant, "1.0.0", BranchBoxRing.General);
        var unknownVersion = await CreateBoxAsync(tenant, version: null, BranchBoxRing.Canary);
        var alreadyCurrent = await CreateBoxAsync(tenant, "2.0.0", BranchBoxRing.Canary);
        var pending = await CreateBoxAsync(tenant, "1.0.0", BranchBoxRing.Canary, enroll: false);
        var release = await RegisterAsync("2.0.0");

        var progress = await WithUowAsync(async () =>
        {
            var plan = await _manager.CreatePlanAsync("Eylül", release.Id, null, 20, null);
            return await _manager.StartPlanAsync(plan.Id);
        });

        progress.Assigned.ShouldBe(1);
        progress.LastMaterialization!.Assigned.ShouldBe(1);
        progress.LastMaterialization.SkippedIncompatible.ShouldBe(1);
        progress.LastMaterialization.AlreadyCurrent.ShouldBe(1);

        var states = await StatesAsync();
        states.Select(x => x.BranchBoxId).ShouldBe(new[] { canary });
        states.Single().TargetVersion.ShouldBe("2.0.0");
        states.Single().Sequence.ShouldBe(1);
        states.ShouldNotContain(x => x.BranchBoxId == general || x.BranchBoxId == unknownVersion ||
                                     x.BranchBoxId == alreadyCurrent || x.BranchBoxId == pending);
    }

    /// <summary>Halka açılışı idempotent: zaten hedeflenmiş kutunun sırası artmaz (kabul kriteri 9).</summary>
    [Fact]
    public async Task Advance_Should_Add_Next_Ring_Without_Redelivering_To_Assigned_Boxes()
    {
        var tenant = Guid.NewGuid();
        var canary = await CreateBoxAsync(tenant, "1.0.0", BranchBoxRing.Canary);
        var early = await CreateBoxAsync(tenant, "1.0.0", BranchBoxRing.Early);
        var release = await RegisterAsync("2.0.0");
        var planId = await StartPlanAsync(release.Id);

        var progress = await WithUowAsync(() => _manager.AdvancePlanAsync(planId));

        progress.CurrentRing.ShouldBe(BranchBoxRing.Early);
        progress.Assigned.ShouldBe(2);
        progress.LastMaterialization!.AlreadyAssigned.ShouldBe(1);
        (await StatesAsync()).Single(x => x.BranchBoxId == canary).Sequence.ShouldBe(1);
        (await StatesAsync()).Single(x => x.BranchBoxId == early).Sequence.ShouldBe(1);
    }

    [Fact]
    public async Task Tenant_Scoped_Plan_Should_Not_Touch_Other_Tenants()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var boxA = await CreateBoxAsync(tenantA, "1.0.0", BranchBoxRing.Canary);
        await CreateBoxAsync(tenantB, "1.0.0", BranchBoxRing.Canary);
        var release = await RegisterAsync("2.0.0");

        await WithUowAsync(async () =>
        {
            var plan = await _manager.CreatePlanAsync("A kiracısı", release.Id, tenantA, 20, null);
            return await _manager.StartPlanAsync(plan.Id);
        });

        var state = (await StatesAsync()).ShouldHaveSingleItem();
        state.BranchBoxId.ShouldBe(boxA);
        state.TenantId.ShouldBe(tenantA);
    }

    /// <summary>Doğrudan atama plandan önce gelir; plan o kutuya dokunmaz.</summary>
    [Fact]
    public async Task Direct_Assignment_Should_Win_Over_Plan()
    {
        var tenant = Guid.NewGuid();
        var box = await CreateBoxAsync(tenant, "1.0.0", BranchBoxRing.Canary);
        var pinned = await RegisterAsync("1.5.0");
        var planned = await RegisterAsync("2.0.0");

        await WithUowAsync(() => _manager.AssignDirectAsync(box, pinned.Id, null, "pilot şubesi sabit kalsın"));
        var progress = await WithUowAsync(async () =>
        {
            var plan = await _manager.CreatePlanAsync("Eylül", planned.Id, null, 20, null);
            return await _manager.StartPlanAsync(plan.Id);
        });

        progress.LastMaterialization!.SkippedDirect.ShouldBe(1);
        var state = (await StatesAsync()).Single();
        state.TargetVersion.ShouldBe("1.5.0");
        state.Source.ShouldBe(BranchBoxDesiredStateSource.Direct);
    }

    [Fact]
    public async Task Direct_Assignment_Should_Reject_Downgrade()
    {
        var box = await CreateBoxAsync(Guid.NewGuid(), "2.0.0", BranchBoxRing.General);
        var older = await RegisterAsync("1.9.0");

        var exception = await Should.ThrowAsync<BusinessException>(() =>
            WithUowAsync(() => _manager.AssignDirectAsync(box, older.Id, null, "deneme")));

        exception.Code.ShouldBe(DevicesErrorCodes.RolloutIncompatibleBox);
    }

    /// <summary>
    /// Kabul kriteri 6: canary eşiği aşınca plan durur, sonraki halka AÇILMAZ ve kuruluma
    /// başlamamış kutuların hedefi geri çekilir; kuruluma başlamış kutuya dokunulmaz.
    /// </summary>
    [Fact]
    public async Task Failure_Threshold_Should_Halt_And_Withdraw_Not_Started_Boxes()
    {
        var tenant = Guid.NewGuid();
        var failing = await CreateBoxAsync(tenant, "1.0.0", BranchBoxRing.Canary);
        var applying = await CreateBoxAsync(tenant, "1.0.0", BranchBoxRing.Canary);
        var waiting = await CreateBoxAsync(tenant, "1.0.0", BranchBoxRing.Canary);
        var early = await CreateBoxAsync(tenant, "1.0.0", BranchBoxRing.Early);
        var release = await RegisterAsync("2.0.0");
        var planId = await StartPlanAsync(release.Id, threshold: 30);

        await ReportAsync(failing, BranchBoxSoftwareUpdateState.RolledBack, "Updater:HealthCheckFailed");
        await ReportAsync(applying, BranchBoxSoftwareUpdateState.Applying);

        // 1/3 = %33 ≥ %30 → ilerletme durdurmaya dönüşür.
        var progress = await WithUowAsync(() => _manager.AdvancePlanAsync(planId));

        progress.Status.ShouldBe(BranchBoxRolloutStatus.Halted);
        progress.CurrentRing.ShouldBe(BranchBoxRing.Canary);

        var states = await StatesAsync();
        states.ShouldNotContain(x => x.BranchBoxId == early);
        states.Single(x => x.BranchBoxId == waiting).HasTarget.ShouldBeFalse();
        states.Single(x => x.BranchBoxId == applying).TargetVersion.ShouldBe("2.0.0");
        states.Single(x => x.BranchBoxId == failing).TargetVersion.ShouldBe("2.0.0");

        var audit = await AuditAsync();
        var halted = audit.Single(x => x.Operation == BranchBoxRolloutOperation.PlanHalted);
        halted.Detail!.ShouldContain("automatic");
        halted.Reason!.ShouldContain("1/3");

        // Durdurulmuş plan gerekçe olmadan sürdürülemez.
        await Should.ThrowAsync<BusinessException>(() =>
            WithUowAsync(() => _manager.ResumePlanAsync(planId, " ")));
    }

    [Fact]
    public async Task Resume_After_Halt_Should_Retarget_Withdrawn_Boxes_With_New_Sequence()
    {
        var tenant = Guid.NewGuid();
        var failing = await CreateBoxAsync(tenant, "1.0.0", BranchBoxRing.Canary);
        var waiting = await CreateBoxAsync(tenant, "1.0.0", BranchBoxRing.Canary);
        var release = await RegisterAsync("2.0.0");
        var planId = await StartPlanAsync(release.Id, threshold: 50);

        await ReportAsync(failing, BranchBoxSoftwareUpdateState.Failed, "x");
        (await WithUowAsync(() => _manager.EvaluatePlanAsync(planId))).ShouldBeTrue();

        var progress = await WithUowAsync(() => _manager.ResumePlanAsync(planId, "arıza sebebi bulundu, kutu yerel"));

        progress.Status.ShouldBe(BranchBoxRolloutStatus.Running);
        var state = (await StatesAsync()).Single(x => x.BranchBoxId == waiting);
        state.TargetVersion.ShouldBe("2.0.0");
        state.Sequence.ShouldBe(3); // atama → geri çekme → yeniden atama
    }

    [Fact]
    public async Task Overlapping_Plan_Should_Be_Rejected()
    {
        var release = await RegisterAsync("2.0.0");
        await WithUowAsync(() => _manager.CreatePlanAsync("Tüm filo", release.Id, null, 20, null));

        var exception = await Should.ThrowAsync<BusinessException>(() =>
            WithUowAsync(() => _manager.CreatePlanAsync("Tek kiracı", release.Id, Guid.NewGuid(), 20, null)));

        exception.Code.ShouldBe(DevicesErrorCodes.RolloutOverlappingPlan);
    }

    /// <summary>Geri çekilen sürüm: plan durur, bekleyen hedefler çekilir, yeni atama yapılamaz.</summary>
    [Fact]
    public async Task Withdrawing_Release_Should_Halt_Plan_And_Clear_Pending_Targets()
    {
        var tenant = Guid.NewGuid();
        var box = await CreateBoxAsync(tenant, "1.0.0", BranchBoxRing.Canary);
        var release = await RegisterAsync("2.0.0");
        var planId = await StartPlanAsync(release.Id);

        await WithUowAsync(() => _manager.WithdrawReleaseAsync(release.Id, "kritik hata"));

        (await WithUowAsync(() => _manager.GetProgressAsync(planId))).Status.ShouldBe(BranchBoxRolloutStatus.Halted);
        (await StatesAsync()).Single(x => x.BranchBoxId == box).HasTarget.ShouldBeFalse();

        var exception = await Should.ThrowAsync<BusinessException>(() =>
            WithUowAsync(() => _manager.AssignDirectAsync(box, release.Id, null, "deneme")));
        exception.Code.ShouldBe(DevicesErrorCodes.RolloutReleaseWithdrawn);
    }

    [Fact]
    public async Task Duplicate_Version_Should_Be_Rejected()
    {
        await RegisterAsync("2.0.0");

        var exception = await Should.ThrowAsync<BusinessException>(() => RegisterAsync("2.0.0"));
        exception.Code.ShouldBe(DevicesErrorCodes.RolloutReleaseVersionExists);
    }

    /* ========================================
     * FAZ 5 - KENDİNİ GÜNCELLEYEBİLME VE ASGARİ GÜVENLİ SÜRÜM
     * ======================================== */

    /// <summary>
    /// Kabul kriteri 8: yazılım kanalı yeteneği olmayan (REST-331 öncesi) kutuya plan hedef
    /// yazmaz, doğrudan atama güvenli bir hatayla reddedilir — yazılan hedef hiç uygulanmazdı.
    /// </summary>
    [Fact]
    public async Task Box_Without_Update_Capability_Should_Be_Skipped_And_Rejected()
    {
        var tenant = Guid.NewGuid();
        var legacy = await CreateBoxAsync(tenant, "1.0.0", BranchBoxRing.Canary, canSelfUpdate: false);
        var release = await RegisterAsync("2.0.0");

        var progress = await WithUowAsync(async () =>
        {
            var plan = await _manager.CreatePlanAsync("Eylül", release.Id, null, 20, null);
            return await _manager.StartPlanAsync(plan.Id);
        });

        progress.LastMaterialization!.SkippedNoAgent.ShouldBe(1);
        (await StatesAsync()).ShouldBeEmpty();

        var exception = await Should.ThrowAsync<BusinessException>(() =>
            WithUowAsync(() => _manager.AssignDirectAsync(legacy, release.Id, null, "deneme")));
        exception.Code.ShouldBe(DevicesErrorCodes.RolloutBoxCannotSelfUpdate);
    }

    /// <summary>
    /// Sürüm zorunlu işaretlenince altındaki kutular HEMEN güvenlik hedefi alır; senkron kesilmez,
    /// bakım penceresi beklenmez. Asgari sürümde ya da üstünde olan ve kendini güncelleyemeyen
    /// kutuya hedef yazılmaz.
    /// </summary>
    [Fact]
    public async Task Marking_Release_Security_Required_Should_Assign_Security_Target_To_Boxes_Below()
    {
        var tenant = Guid.NewGuid();
        var below = await CreateBoxAsync(tenant, "1.0.0", BranchBoxRing.General);
        var atMinimum = await CreateBoxAsync(tenant, "2.0.0", BranchBoxRing.General);
        var legacy = await CreateBoxAsync(tenant, "1.0.0", BranchBoxRing.General, canSelfUpdate: false);
        var release = await RegisterAsync("2.0.0");

        await WithUowAsync(() => _manager.SetReleaseSecurityRequiredAsync(release.Id, true, "CVE düzeltmesi"));

        var state = (await StatesAsync()).ShouldHaveSingleItem();
        state.BranchBoxId.ShouldBe(below);
        state.Source.ShouldBe(BranchBoxDesiredStateSource.Security);
        state.TargetVersion.ShouldBe("2.0.0");
        state.IsSecurityRequired.ShouldBeTrue();
        (await AuditAsync()).ShouldContain(x => x.Operation == BranchBoxRolloutOperation.SecurityAssigned &&
                                                x.BranchBoxId == below);

        var compliance = await WithUowAsync(() => _manager.GetComplianceAsync());
        compliance.MinimumSafeVersion.ShouldBe("2.0.0");
        compliance.Boxes.Select(x => x.BranchBoxId).ShouldBe(new[] { below, legacy }, ignoreOrder: true);
        compliance.Boxes.Single(x => x.BranchBoxId == legacy).CanSelfUpdate.ShouldBeFalse();
        compliance.Boxes.ShouldNotContain(x => x.BranchBoxId == atMinimum);
    }

    /// <summary>
    /// Güvenlik hedefi asgari sürümün KENDİSİdir (kanıtlanmış düzeltme), canary'deki en yeni sürüm
    /// değil. Kutu o pakete uyumsuzsa asgari sürümün üstündeki en düşük uyumlu sürüm seçilir.
    /// </summary>
    [Fact]
    public async Task Security_Target_Should_Prefer_Minimum_Then_Lowest_Compatible_Above()
    {
        var tenant = Guid.NewGuid();
        var box = await CreateBoxAsync(tenant, "1.0.0", BranchBoxRing.General);
        var oldBox = await CreateBoxAsync(tenant, "0.5.0", BranchBoxRing.General);
        await RegisterAsync("2.0.0", securityRequired: true);
        await RegisterAsync("2.1.0", minimumCurrentVersion: "0.1.0");
        await RegisterAsync("3.0.0", minimumCurrentVersion: "0.1.0");

        var states = await StatesAsync();

        states.Single(x => x.BranchBoxId == box).TargetVersion.ShouldBe("2.0.0");

        // 2.0.0 en az 1.0.0'dan yükseltir; 0.5.0'daki kutu için yol 2.1.0'dan geçer.
        states.Single(x => x.BranchBoxId == oldBox).TargetVersion.ShouldBe("2.1.0");
    }

    /// <summary>Asgari sürümün altındaki bir sabitleme (doğrudan atama) güvenlik hedefine yenilir.</summary>
    [Fact]
    public async Task Security_Target_Should_Override_Direct_Pin_Below_Minimum()
    {
        var tenant = Guid.NewGuid();
        var box = await CreateBoxAsync(tenant, "1.0.0", BranchBoxRing.General);
        var pinned = await RegisterAsync("1.5.0");
        await WithUowAsync(() => _manager.AssignDirectAsync(box, pinned.Id, null, "pilot"));

        var security = await RegisterAsync("2.0.0");
        await WithUowAsync(() => _manager.SetReleaseSecurityRequiredAsync(security.Id, true, "CVE"));

        var state = (await StatesAsync()).Single();
        state.Source.ShouldBe(BranchBoxDesiredStateSource.Security);
        state.TargetVersion.ShouldBe("2.0.0");
        state.Sequence.ShouldBe(2);
    }

    /// <summary>Asgari sürümün altındaki sürüm ne plana ne kutuya atanabilir.</summary>
    [Fact]
    public async Task Release_Below_Minimum_Should_Not_Be_Planned_Or_Assigned()
    {
        var box = await CreateBoxAsync(Guid.NewGuid(), "1.0.0", BranchBoxRing.General);
        var old = await RegisterAsync("1.5.0");
        await RegisterAsync("2.0.0", securityRequired: true);

        (await Should.ThrowAsync<BusinessException>(() =>
                WithUowAsync(() => _manager.CreatePlanAsync("Eski", old.Id, null, 20, null))))
            .Code.ShouldBe(DevicesErrorCodes.RolloutBelowMinimumVersion);

        (await Should.ThrowAsync<BusinessException>(() =>
                WithUowAsync(() => _manager.AssignDirectAsync(box, old.Id, null, "deneme"))))
            .Code.ShouldBe(DevicesErrorCodes.RolloutBelowMinimumVersion);
    }

    /// <summary>Daha YENİ sürümlü plan güvenlik hedefini geçebilir; aynı sürümlü plan dokunmaz.</summary>
    [Fact]
    public async Task Newer_Plan_Should_Supersede_Security_Target()
    {
        var tenant = Guid.NewGuid();
        var box = await CreateBoxAsync(tenant, "1.0.0", BranchBoxRing.Canary);
        await RegisterAsync("2.0.0", securityRequired: true);
        var newer = await RegisterAsync("2.5.0");

        var planId = await StartPlanAsync(newer.Id);

        var state = (await StatesAsync()).Single(x => x.BranchBoxId == box);
        state.Source.ShouldBe(BranchBoxDesiredStateSource.Rollout);
        state.RolloutPlanId.ShouldBe(planId);
        state.TargetVersion.ShouldBe("2.5.0");

        // Güvenlik zorunluluğu daha yeni hedefe gidildiği için yeniden atama gerektirmez.
        (await WithUowAsync(() => _manager.EnforceMinimumVersionAsync(
                WithFleet(() => _boxRepository.GetAsync(box)))))!
            .TargetVersion.ShouldBe("2.5.0");
    }

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    private BranchBox WithFleet(Func<Task<BranchBox>> read)
    {
        using (_dataFilter.Disable<IMultiTenant>())
        using (_dataFilter.Disable<IMultiOrganizationUnit>())
        {
            return read().GetAwaiter().GetResult();
        }
    }

    private async Task<Guid> CreateBoxAsync(
        Guid tenantId,
        string? version,
        BranchBoxRing ring,
        bool enroll = true,
        bool canSelfUpdate = true)
    {
        var box = new BranchBox(Guid.NewGuid(), Guid.NewGuid(), "Kutu " + Guid.NewGuid().ToString("N")[..6])
        {
            TenantId = tenantId
        };
        box.SetRing(ring);

        if (enroll)
        {
            box.CompleteEnrollment("HASH", DateTime.UtcNow);
            box.RecordHeartbeat(DateTime.UtcNow, version, null, 0, 0, null, null, null, null, null, false, 0);
        }

        await WithUowAsync(async () =>
        {
            using (GetRequiredService<ICurrentTenant>().Change(tenantId))
            {
                await _boxRepository.InsertAsync(box, autoSave: true);

                // bkz. REST-331 Faz 5 - kutunun yazılım kanalı yeteneği REST-330 projeksiyonundan
                // okunur; REST-331 öncesi kutu bu satırı hiç üretmez.
                if (canSelfUpdate)
                {
                    var health = new BranchBoxChannelHealth(Guid.NewGuid(), tenantId, box.OrganizationUnitId, box.Id,
                        Restaurant.Devices.ChannelHealth.BranchBoxChannel.SoftwareRollout);
                    health.ApplyReport(new Restaurant.Devices.ChannelHealth.BranchBoxChannelReport
                    {
                        Channel = Restaurant.Devices.ChannelHealth.BranchBoxChannel.SoftwareRollout,
                        CapabilityVersion = 1
                    }, DateTime.UtcNow, out _);
                    await GetRequiredService<IRepository<BranchBoxChannelHealth, Guid>>().InsertAsync(health, autoSave: true);
                }
            }

            return box.Id;
        });

        return box.Id;
    }

    private Task<BranchBoxRelease> RegisterAsync(
        string version,
        bool securityRequired = false,
        string? minimumCurrentVersion = "1.0.0") =>
        WithUowAsync(() => _manager.RegisterReleaseAsync(
            new BranchBoxReleaseRegistration(version, "restaurant-branchbox", "win-x64", minimumCurrentVersion, null,
                "Schema_" + version, new string('a', 64), new string('b', 64), 1024, "release-2026",
                DateTime.UtcNow, null, "{}", version + "/x.zip"),
            isSecurityRequired: securityRequired,
            notes: null));

    private Task<Guid> StartPlanAsync(Guid releaseId, int threshold = 20) =>
        WithUowAsync(async () =>
        {
            var plan = await _manager.CreatePlanAsync("Plan", releaseId, null, threshold, null);
            await _manager.StartPlanAsync(plan.Id);
            return plan.Id;
        });

    private Task ReportAsync(Guid boxId, BranchBoxSoftwareUpdateState state, string? errorCode = null) =>
        WithUowAsync(async () =>
        {
            using (_dataFilter.Disable<IMultiTenant>())
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var desired = await _stateRepository.SingleAsync(x => x.BranchBoxId == boxId);
                desired.RecordReport(desired.Sequence, state, errorCode, DateTime.UtcNow).ShouldBeTrue();
                await _stateRepository.UpdateAsync(desired, autoSave: true);
            }

            return true;
        });

    private Task<List<BranchBoxDesiredState>> StatesAsync() =>
        WithUowAsync(async () =>
        {
            using (_dataFilter.Disable<IMultiTenant>())
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                return await _stateRepository.GetListAsync();
            }
        });

    private Task<List<BranchBoxRolloutAuditLog>> AuditAsync() =>
        WithUowAsync(() => _auditRepository.GetListAsync());

    private async Task<T> WithUowAsync<T>(Func<Task<T>> action)
    {
        T result = default!;
        await WithUnitOfWorkAsync(async () => result = await action());
        return result;
    }

    private Task WithUowAsync(Func<Task> action) => WithUnitOfWorkAsync(action);
}
