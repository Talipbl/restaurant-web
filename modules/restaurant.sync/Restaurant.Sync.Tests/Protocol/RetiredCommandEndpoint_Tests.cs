using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Shouldly;
using Xunit;

namespace Restaurant.Sync.Tests.Protocol;

/// <summary>
/// Bulut kutudan komut almaz: komut gönderen eski kutu uç noktayı bulamaz. Olay ucunun bulunduğu
/// karşılaştırma, 404'ün sync controller'larının yüklenmemesinden gelmediğini gösterir.
/// </summary>
public class RetiredCommandEndpoint_Tests : SyncIntegrationTestBase
{
    [Fact]
    public async Task Should_Return_Not_Found_When_Box_Posts_A_Command()
    {
        var commands = await PostEmptyAsync("api/sync/commands");
        var events = await PostEmptyAsync("api/sync/events");

        commands.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        events.StatusCode.ShouldNotBe(HttpStatusCode.NotFound);
    }

    private Task<HttpResponseMessage> PostEmptyAsync(string url) =>
        Client.PostAsync(url, new StringContent("{}", Encoding.UTF8, "application/json"));
}
