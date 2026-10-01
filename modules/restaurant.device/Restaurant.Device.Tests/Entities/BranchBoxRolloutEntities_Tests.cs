using Restaurant.Devices.Entities;
using Restaurant.Devices.Rollout;
using Shouldly;
using System;
using Volo.Abp;
using Xunit;

namespace Restaurant.Devices.Tests.Entities;

/// <summary>bkz. REST-331 - sürüm, plan ve hedef durumun entity kuralları.</summary>
public class BranchBoxRolloutEntities_Tests
{
    private static readonly DateTime Now = new(2026, 9, 18, 12, 0, 0, DateTimeKind.Utc);

    /* ========================================
     * SÜRÜM UYUMLULUĞU
     * ======================================== */

    [Theory]
    [InlineData(null, false)]          // sürümü bilinmeyen kutuya hedef atanmaz
    [InlineData("garbage", false)]
    [InlineData("1.0.0", false)]       // aralık altı
    [InlineData("1.2.0", true)]
    [InlineData("1.4.0", true)]
    [InlineData("1.5.0", false)]       // aynı sürüm "yükseltme" değildir
    [InlineData("1.6.0", false)]       // eski sürüme düşüş
    [InlineData("1.9.0", false)]       // aralık üstü
    public void Release_Should_Only_Upgrade_From_Supported_Older_Versions(string? current, bool expected)
    {
        Release("1.5.0", minimum: "1.1.0", maximum: "1.8.0").CanUpgradeFrom(current).ShouldBe(expected);
    }

    [Fact]
    public void Withdrawn_Release_Should_Not_Be_Assignable()
    {
        var release = Release("2.0.0");
        release.Withdraw();

        Should.Throw<BusinessException>(release.EnsureAssignable)
            .Code.ShouldBe(DevicesErrorCodes.RolloutReleaseWithdrawn);
    }

    /* ========================================
     * PLAN YAŞAM DÖNGÜSÜ
     * ======================================== */

    [Fact]
    public void Plan_Should_Open_Rings_In_Order_And_Complete_After_General()
    {
        var plan = Plan();

        plan.Start(Now);
        plan.CurrentRing.ShouldBe(BranchBoxRing.Canary);

        plan.Advance(Now).ShouldBeTrue();
        plan.CurrentRing.ShouldBe(BranchBoxRing.Early);

        plan.Advance(Now).ShouldBeTrue();
        plan.CurrentRing.ShouldBe(BranchBoxRing.General);

        plan.Advance(Now).ShouldBeFalse();
        plan.Status.ShouldBe(BranchBoxRolloutStatus.Completed);
        plan.FinishedAt.ShouldBe(Now);
    }

    [Fact]
    public void Halted_Plan_Should_Not_Advance_Until_Resumed()
    {
        var plan = Plan();
        plan.Start(Now);
        plan.Halt("eşik", Now);

        Should.Throw<BusinessException>(() => plan.Advance(Now))
            .Code.ShouldBe(DevicesErrorCodes.RolloutInvalidTransition);

        plan.Resume();
        plan.Status.ShouldBe(BranchBoxRolloutStatus.Running);
        plan.HaltReason.ShouldBeNull();
        plan.Advance(Now).ShouldBeTrue();
    }

    [Fact]
    public void Draft_Plan_Should_Not_Advance()
    {
        Should.Throw<BusinessException>(() => Plan().Advance(Now))
            .Code.ShouldBe(DevicesErrorCodes.RolloutInvalidTransition);
    }

    [Theory]
    [InlineData(1, 1, 20, true)]     // tek kutuluk canary: tek arıza %100
    [InlineData(10, 1, 20, false)]   // büyük halkada tek arıza durdurmaz
    [InlineData(10, 2, 20, true)]
    [InlineData(10, 0, 20, false)]
    [InlineData(0, 0, 20, false)]
    public void Failure_Threshold_Should_Be_Percentage_Of_Assigned(int assigned, int failed, int threshold, bool expected)
    {
        Plan(threshold).ExceedsFailureThreshold(assigned, failed).ShouldBe(expected);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public void Threshold_Out_Of_Range_Should_Be_Rejected(int threshold)
    {
        Should.Throw<BusinessException>(() => Plan(threshold))
            .Code.ShouldBe(DevicesErrorCodes.RolloutInvalidThreshold);
    }

    [Fact]
    public void Global_Plan_Should_Overlap_Every_Tenant_Scope()
    {
        var tenant = Guid.NewGuid();

        Plan().Overlaps(tenant).ShouldBeTrue();
        Plan(scopeTenantId: tenant).Overlaps(null).ShouldBeTrue();
        Plan(scopeTenantId: tenant).Overlaps(tenant).ShouldBeTrue();
        Plan(scopeTenantId: tenant).Overlaps(Guid.NewGuid()).ShouldBeFalse();
    }

    /* ========================================
     * HEDEF DURUM (kabul kriteri 9)
     * ======================================== */

    [Fact]
    public void Every_Change_Should_Advance_Sequence_And_Reset_Report()
    {
        var state = new BranchBoxDesiredState(Guid.NewGuid(), Box(), Now);
        var release = Release("2.0.0");

        state.Assign(release, BranchBoxDesiredStateSource.Direct, null, null, Now);
        state.Sequence.ShouldBe(1);
        state.RecordReport(1, BranchBoxSoftwareUpdateState.Downloading, null, Now).ShouldBeTrue();

        state.Clear(Now);
        state.Sequence.ShouldBe(2);
        state.HasTarget.ShouldBeFalse();
        state.ReportedState.ShouldBeNull();

        // Hedefi olmayan satırı temizlemek sıra ÜRETMEZ: kutu boş yere yeni teslimat görmesin.
        state.Clear(Now);
        state.Sequence.ShouldBe(2);
    }

    /// <summary>Geri çekilmiş bir hedefin geç gelen raporu yeni teslimatın sonucunu bozmaz.</summary>
    [Fact]
    public void Report_For_Stale_Sequence_Should_Be_Ignored()
    {
        var state = new BranchBoxDesiredState(Guid.NewGuid(), Box(), Now);
        state.Assign(Release("2.0.0"), BranchBoxDesiredStateSource.Direct, null, null, Now);
        state.Assign(Release("2.1.0"), BranchBoxDesiredStateSource.Direct, null, null, Now);

        state.RecordReport(1, BranchBoxSoftwareUpdateState.Failed, "x", Now).ShouldBeFalse();
        state.ReportedState.ShouldBeNull();

        state.RecordReport(2, BranchBoxSoftwareUpdateState.Healthy, null, Now).ShouldBeTrue();
        state.ReportedState.ShouldBe(BranchBoxSoftwareUpdateState.Healthy);
    }

    [Fact]
    public void Security_Flag_Change_Should_Reach_Pending_Target_With_New_Sequence()
    {
        var release = Release("2.0.0");
        var state = new BranchBoxDesiredState(Guid.NewGuid(), Box(), Now);
        state.Assign(release, BranchBoxDesiredStateSource.Direct, null, null, Now);

        release.SetSecurityRequired(true);
        state.RefreshSecurityRequirement(release, Now);

        state.IsSecurityRequired.ShouldBeTrue();
        state.Sequence.ShouldBe(2);

        // Değişiklik yoksa sıra oynamaz.
        state.RefreshSecurityRequirement(release, Now);
        state.Sequence.ShouldBe(2);
    }

    [Fact]
    public void Withdrawn_Release_Should_Not_Be_Assigned_To_Box()
    {
        var release = Release("2.0.0");
        release.Withdraw();

        Should.Throw<BusinessException>(() => new BranchBoxDesiredState(Guid.NewGuid(), Box(), Now)
            .Assign(release, BranchBoxDesiredStateSource.Direct, null, null, Now));
    }

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    internal static BranchBoxRelease Release(string version, string? minimum = null, string? maximum = null) =>
        new(Guid.NewGuid(), version, "restaurant-branchbox", "win-x64", minimum, maximum,
            "20260918000000_Schema", new string('a', 64), new string('b', 64), 1024, "release-2026",
            Now, null, "{}", $"{version}/x.zip", isSecurityRequired: false, notes: null);

    private static BranchBoxRolloutPlan Plan(int threshold = 20, Guid? scopeTenantId = null) =>
        new(Guid.NewGuid(), "Eylül sürümü", Release("2.0.0"), scopeTenantId, threshold, null);

    private static BranchBox Box() => new(Guid.NewGuid(), Guid.NewGuid(), "Kutu");
}
