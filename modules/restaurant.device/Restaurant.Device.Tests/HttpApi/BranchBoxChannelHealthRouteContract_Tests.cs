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

    /// <summary>
    /// bkz. REST-331 - rollout yönetiminin HER ucu host önekinde ve fiilen map'lenmiş olmalı.
    /// Boş liste "hepsi host önekinde" diye yeşil geçmesin diye sayı da sınanır.
    /// </summary>
    [Theory]
    [InlineData(typeof(HostBranchBoxChannelHealthController), 2)]
    [InlineData(typeof(HostBranchBoxReleaseController), 5)]
    [InlineData(typeof(HostBranchBoxRolloutController), 11)]
    [InlineData(typeof(HostBranchBoxDesiredStateController), 4)]
    [InlineData(typeof(HostBranchBoxCertificateController), 2)]
    public void Host_Controllers_Should_Be_Mapped_Only_Under_Host_Prefix(System.Type controller, int expectedActions)
    {
        var actions = GetRequiredService<IActionDescriptorCollectionProvider>()
            .ActionDescriptors.Items
            .OfType<ControllerActionDescriptor>()
            .Where(x => x.ControllerTypeInfo.AsType() == controller)
            .ToList();

        actions.Count.ShouldBe(expectedActions);
        actions.ShouldAllBe(x => x.AttributeRouteInfo!.Template!.StartsWith("api/host/"));
    }

    /// <summary>
    /// bkz. REST-331 Faz 2 - kutunun çağırdığı rollout uçları heartbeat'le aynı (kiracı) önekte.
    /// Paket indirme GET olmak zorunda: aralık isteği (kaldığı yerden devam) yalnız GET/HEAD'de işlenir.
    /// </summary>
    [Theory]
    [InlineData("api/devices/branch-boxes/desired-state", "POST")]
    [InlineData("api/devices/branch-boxes/desired-state/report", "POST")]
    [InlineData("api/devices/branch-boxes/{boxId}/releases/{releaseId}/package", "GET")]
    public void Rollout_Agent_Routes_Should_Be_Mapped(string template, string method)
    {
        var action = GetRequiredService<IActionDescriptorCollectionProvider>()
            .ActionDescriptors.Items
            .OfType<ControllerActionDescriptor>()
            .SingleOrDefault(x => x.ControllerTypeInfo.AsType() == typeof(BranchBoxRolloutAgentController)
                                  && x.AttributeRouteInfo?.Template == template);

        action.ShouldNotBeNull($"{template} route tablosunda yok");
        HttpMethods(action).ShouldBe(new[] { method });
    }

    /// <summary>
    /// bkz. REST-331 Faz 4/5 - kutunun sertifika ucu (POST, kimlik sırrıyla) ve kiracının okuma ucu
    /// (GET) aynı önekte ama ayrı controller'larda: biri anonim + sırla, diğeri izinle korunur.
    /// </summary>
    [Theory]
    [InlineData(typeof(BranchBoxCertificateAgentController), "api/devices/branch-boxes/certificate", "POST")]
    [InlineData(typeof(BranchBoxCertificateController), "api/devices/branch-boxes/{id}/certificate", "GET")]
    public void Certificate_Routes_Should_Be_Mapped(System.Type controller, string template, string method)
    {
        var action = GetRequiredService<IActionDescriptorCollectionProvider>()
            .ActionDescriptors.Items
            .OfType<ControllerActionDescriptor>()
            .SingleOrDefault(x => x.ControllerTypeInfo.AsType() == controller
                                  && x.AttributeRouteInfo?.Template == template);

        action.ShouldNotBeNull($"{template} route tablosunda yok");
        HttpMethods(action).ShouldBe(new[] { method });
    }

    private static string[] HttpMethods(ActionDescriptor action) =>
        action.ActionConstraints!
            .OfType<HttpMethodActionConstraint>()
            .SelectMany(x => x.HttpMethods)
            .ToArray();
}
