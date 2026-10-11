using System.Linq;
using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Restaurant.Sync.BranchCommands;
using Restaurant.Sync.Controllers;
using Restaurant.Sync.Replay;
using Shouldly;
using Volo.Abp.Auditing;
using Volo.Abp.Uow;
using Volo.Abp;
using Xunit;

namespace Restaurant.Sync.Tests.Replay;

public class ReplayHttpContractTests
{
    [Fact]
    public void Controller_yalniz_post_ve_sabit_route_acmali()
    {
        typeof(SyncCommandController).GetCustomAttribute<RouteAttribute>()!.Template.ShouldBe("api/sync/commands");
        typeof(SyncCommandController).GetCustomAttribute<RemoteServiceAttribute>()!.Name
            .ShouldBe(SyncRemoteServiceConsts.RemoteServiceName);
        typeof(SyncCommandController).IsDefined(typeof(AllowAnonymousAttribute), true).ShouldBeTrue();
        typeof(SyncCommandController).IsDefined(typeof(DisableAuditingAttribute), true).ShouldBeTrue();
        var method = typeof(SyncCommandController).GetMethod(nameof(SyncCommandController.SubmitAsync))!;
        method.IsDefined(typeof(HttpPostAttribute), true).ShouldBeTrue();
        method.GetCustomAttribute<UnitOfWorkAttribute>()!.IsDisabled.ShouldBeTrue();
        typeof(SyncCommandController).GetMethods(BindingFlags.Instance | BindingFlags.Public)
            .Count(x => x.DeclaringType == typeof(SyncCommandController)).ShouldBe(1);
    }

    [Fact]
    public void Kayit_listesi_tum_offline_satis_komutlarini_kapsamali()
    {
        // 15 envanter komutu. Sipariş, ödeme, kasa ve iş günü kutudan olayla gelir, kayıtta yoktur.
        var registry = new SyncReplayRegistry();
        registry.SupportedCommandCount.ShouldBe(15);
        registry.SupportedPolicies.Count.ShouldBe(15);
        registry.SupportedCommandNames.ShouldNotContain("CreateOrder");
        registry.SupportedCommandNames.ShouldNotContain("AddPayment");
        registry.SupportedCommandNames.ShouldNotContain("OpenCashSession");
        registry.SupportedCommandNames.ShouldNotContain("CloseBusinessDay");
        registry.SupportedPolicies.ShouldAllBe(x => !string.IsNullOrWhiteSpace(x));
    }

    [Fact]
    public void Kutuya_yonlendirilen_her_envanter_komutu_bulutta_replay_edilebilmeli()
    {
        // Kutuda çalışan komut outbox'a aynı adla düşer; bulut kaydında yoksa replay kalıcı reddedilir
        // ve bulut tarafındaki BranchCommand hiç tamamlanmaz.
        var inventoryCommands = typeof(InventoryBranchCommandNames)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(x => ((string)x.GetRawConstantValue()!)["Inventory.".Length..])
            .ToArray();

        inventoryCommands.Length.ShouldBe(15);
        inventoryCommands.Except(new SyncReplayRegistry().SupportedCommandNames).ShouldBeEmpty();
    }
}
