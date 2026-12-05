using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Restaurant.Sync.Controllers;
using Shouldly;
using System.Linq;
using System.Reflection;
using Xunit;

namespace Restaurant.Sync.Tests.Bootstrap;

/// <summary>
/// Host'un geçiş uçları: tek eylem Geçişi başlat, yanında hazırlık kartı ve iptal. Ayrı "paketi
/// hazırla" ve "aktive et" uçları yoktur. Sync test host'u HTTP katmanını yüklemediği için sözleşme
/// controller'ın özniteliklerinden okunur; kalan komşu uçların varlığı da sınanır ki boş bir liste
/// "kaldırıldı" diye yeşil geçmesin.
/// </summary>
public class HostBranchBootstrapHttpContract_Tests
{
    [Fact]
    public void Should_Expose_Start_Cutover_And_No_Separate_Prepare_Or_Activate()
    {
        typeof(HostBranchBootstrapController)
            .GetCustomAttribute<RouteAttribute>()!
            .Template.ShouldBe("api/host/sync/bootstrap");

        var routes = typeof(HostBranchBootstrapController)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .SelectMany(m => m.GetCustomAttributes<HttpMethodAttribute>()
                .Select(a => $"{a.HttpMethods.Single()} {a.Template}"))
            .OrderBy(x => x)
            .ToArray();

        routes.ShouldBe(new[]
        {
            "GET readiness/{boxId}",
            "POST abort-cutover",
            "POST start-cutover"
        });
    }
}
