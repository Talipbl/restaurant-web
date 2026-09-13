using Microsoft.AspNetCore.Mvc;
using Restaurant.Sync.Controllers;
using Shouldly;
using System.Linq;
using System.Reflection;
using Xunit;

namespace Restaurant.Sync.Tests.Bootstrap;

public class HostCutoverAuthorizationHttpContract_Tests
{
    [Fact]
    public void Open_authorization_should_be_exposed_only_under_host_prefix()
    {
        typeof(HostCutoverAuthorizationController)
            .GetCustomAttribute<RouteAttribute>()!
            .Template.ShouldBe("api/host/sync/cutover-authorizations");

        var method = typeof(HostCutoverAuthorizationController)
            .GetMethod(nameof(HostCutoverAuthorizationController.GetOpenForBoxAsync))!;

        method.GetCustomAttributes<HttpGetAttribute>()
            .Single()
            .Template.ShouldBe("by-box/{boxId}/open");
    }
}
