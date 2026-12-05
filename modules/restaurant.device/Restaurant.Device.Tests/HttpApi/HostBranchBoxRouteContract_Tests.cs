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
/// Host'un kutu uçları fiilî route tablosunda. Onay istemeyen doğrudan aktivasyon ucu
/// (<c>{id}/activate</c>) yoktur: geçişin tek yolu Geçişi başlattır. Komşu uçların map'li olduğu da
/// sınanır ki controller hiç yüklenmediğinde "yok" testi boşuna yeşil geçmesin.
/// </summary>
public class HostBranchBoxRouteContract_Tests : DevicesIntegrationTestBase
{
    [Fact]
    public void Should_Map_Install_File_And_Not_Direct_Activation()
    {
        var routes = GetRequiredService<IActionDescriptorCollectionProvider>()
            .ActionDescriptors.Items
            .OfType<ControllerActionDescriptor>()
            .Where(x => x.ControllerTypeInfo.AsType() == typeof(HostBranchBoxController))
            .Select(x => $"{x.ActionConstraints!.OfType<HttpMethodActionConstraint>().Single().HttpMethods.Single()} {x.AttributeRouteInfo!.Template}")
            .ToList();

        routes.ShouldContain("POST api/host/devices/branch-boxes/{id}/install-file");
        routes.ShouldContain("POST api/host/devices/branch-boxes/{id}/install-package");
        routes.ShouldContain("GET api/host/devices/branch-boxes/install-package/releases");
        routes.ShouldContain("POST api/host/devices/branch-boxes/{id}/revoke");
        routes.ShouldContain("POST api/host/devices/branch-boxes/{id}/enrollment-token");
        routes.ShouldNotContain(x => x.EndsWith("/{id}/activate"));
    }
}
