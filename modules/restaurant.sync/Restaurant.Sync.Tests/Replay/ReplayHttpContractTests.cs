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
}
