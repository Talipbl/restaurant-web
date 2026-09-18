using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ActionConstraints;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Restaurant.Devices.Controllers;
using Restaurant.Devices.Tests;
using Shouldly;
using System.Linq;
using Xunit;

namespace Restaurant.Devices.HttpApi;

/// <summary>
/// bkz. REST-330 - kanal sağlığı uçları fiilî route tablosunda. Reflection yetmez: controller'ın
/// assembly'si MVC uygulama parçası değilse yol sessizce 404 döner (bkz. CLAUDE.md).
/// Host uçları <c>api/host/...</c> önekinde kalmalı: kutunun önek bazlı beyaz listesi host
/// yönetimini bu sayede şube LAN'ına hiç açamaz.
/// </summary>
public class BranchBoxChannelHealthRouteContract_Tests : DevicesIntegrationTestBase
{
    [Theory]
    [InlineData(nameof(BranchBoxChannelHealthController), "api/devices/branch-boxes/channel-health")]
    [InlineData(nameof(BranchBoxChannelHealthController), "api/devices/branch-boxes/{id}/channel-health/history")]
    [InlineData(nameof(HostBranchBoxChannelHealthController), "api/host/devices/branch-boxes/channel-health")]
    [InlineData(nameof(HostBranchBoxChannelHealthController), "api/host/devices/branch-boxes/{id}/channel-health/history")]
    public void Channel_Health_Routes_Should_Be_Mapped_As_Get(string controllerType, string template)
    {
        var action = GetRequiredService<IActionDescriptorCollectionProvider>()
            .ActionDescriptors.Items
            .OfType<ControllerActionDescriptor>()
            .SingleOrDefault(x => x.ControllerTypeInfo.Name == controllerType
                                  && x.AttributeRouteInfo?.Template == template);

        action.ShouldNotBeNull($"{template} route tablosunda yok");
        HttpMethods(action).ShouldBe(new[] { "GET" });
    }

    [Fact]
    public void Host_Channel_Health_Controller_Should_Only_Use_Host_Prefix()
    {
        GetRequiredService<IActionDescriptorCollectionProvider>()
            .ActionDescriptors.Items
            .OfType<ControllerActionDescriptor>()
            .Where(x => x.ControllerTypeInfo.AsType() == typeof(HostBranchBoxChannelHealthController))
            .ShouldAllBe(x => x.AttributeRouteInfo!.Template!.StartsWith("api/host/"));
    }

    private static string[] HttpMethods(ActionDescriptor action) =>
        action.ActionConstraints!
            .OfType<HttpMethodActionConstraint>()
            .SelectMany(x => x.HttpMethods)
            .ToArray();
}
