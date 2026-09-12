using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Restaurant.BranchBox.Middlewares;
using Shouldly;
using Xunit;

namespace Restaurant.BranchBox.Tests;

public class ApiAllowListMiddleware_Tests
{
    [Fact]
    public async Task Ownership_Admin_Endpoint_Should_Not_Be_Exposed_On_BranchBox()
    {
        var middleware = new ApiAllowListMiddleware(Options.Create(new BranchBoxOptions()));
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/order-admin/orders/00000000-0000-0000-0000-000000000001/ownership/transfer";
        var nextCalled = false;

        await middleware.InvokeAsync(context, _ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        nextCalled.ShouldBeFalse();
        context.Response.StatusCode.ShouldBe(StatusCodes.Status404NotFound);
    }

    [Fact]
    public async Task Status_Endpoint_Should_Be_Allowed_On_BranchBox()
    {
        var middleware = new ApiAllowListMiddleware(Options.Create(new BranchBoxOptions()));
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/branchbox/status";
        var nextCalled = false;

        await middleware.InvokeAsync(context, _ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        nextCalled.ShouldBeTrue();
    }

    /// <summary>
    /// bkz. REST-319 - kutuya aktarılan geçmiş yerel ekranlarda OKUNABİLİR.
    /// </summary>
    [Fact]
    public async Task Transferred_History_Should_Be_Readable_On_BranchBox()
    {
        var context = await InvokeAsync("/api/inventory/stock-transactions", HttpMethods.Get);

        context.NextCalled.ShouldBeTrue();
    }

    /// <summary>
    /// Aynı yol YAZMAYA kapalıdır: kapsam kararı "satış + salt okunur geçmiş" (bkz. ADR.md).
    /// Bu controller'lar okuma ve yazmayı aynı önekte topladığı için ayrım fiilden yapılıyor;
    /// yapılmasaydı kutuda üretilen bir mal kabulünü bulut hiç görmeyecekti.
    /// </summary>
    [Theory]
    [InlineData("/api/inventory/stock-counts")]
    [InlineData("/api/inventory/goods-receipts")]
    [InlineData("/api/recipes")]
    public async Task Transferred_History_Should_Not_Be_Writable_On_BranchBox(string path)
    {
        var context = await InvokeAsync(path, HttpMethods.Post);

        context.NextCalled.ShouldBeFalse();
        context.StatusCode.ShouldBe(StatusCodes.Status404NotFound);
    }

    /// <summary>
    /// bkz. REST-322 kabul kriteri 9 - <b>host uçları kutu beyaz listesinde bulunmaz.</b>
    ///
    /// <para>
    /// Host yürütmesi (kutu envanteri, provizyon, paket üretimi, aktivasyon, acil iptal) şube
    /// LAN'ına açılacak bir yüzey değildir. Koruma önek düzeyinde: bütün host uçları
    /// <c>/api/host/...</c> altındadır, yani beyaz listeye bir gün eklenen tek bir kiracı öneki
    /// onları kazara açamaz. Bu test o öneki bir sözleşme hâline getiriyor.
    /// </para>
    /// </summary>
    [Theory]
    [InlineData("/api/host/devices/branch-boxes", "GET")]
    [InlineData("/api/host/devices/branch-boxes", "POST")]
    [InlineData("/api/host/sync/bootstrap/prepare", "POST")]
    [InlineData("/api/host/sync/bootstrap/activate", "POST")]
    [InlineData("/api/host/sync/bootstrap/abort-cutover", "POST")]
    public async Task Host_Endpoints_Should_Not_Be_Exposed_On_BranchBox(string path, string method)
    {
        var context = await InvokeAsync(path, method);

        context.NextCalled.ShouldBeFalse();
        context.StatusCode.ShouldBe(StatusCodes.Status404NotFound);
    }

    /// <summary>
    /// bkz. REST-322 - geçiş ONAYI da kutudan verilemez. Kiracı önekinde olması onu beyaz
    /// listeye sokmaz; onay bulut portalından verilir. Kutunun kendi ekranından şubenin yazmaya
    /// kapanmasına izin verilebilmesi, onaylayan ile yürüten tarafın ayrımını anlamsız kılardı.
    /// </summary>
    [Fact]
    public async Task Cutover_Approval_Should_Not_Be_Exposed_On_BranchBox()
    {
        var context = await InvokeAsync("/api/sync/cutover-authorizations", HttpMethods.Post);

        context.NextCalled.ShouldBeFalse();
        context.StatusCode.ShouldBe(StatusCodes.Status404NotFound);
    }

    /// <summary>Satış uç noktaları hem okur hem yazar; salt-okunur ayrımı onları etkilemez.</summary>
    [Fact]
    public async Task Sales_Endpoints_Should_Still_Accept_Writes()
    {
        var context = await InvokeAsync("/api/order/orders", HttpMethods.Post);

        context.NextCalled.ShouldBeTrue();
    }

    private static async Task<(bool NextCalled, int StatusCode)> InvokeAsync(string path, string method)
    {
        var middleware = new ApiAllowListMiddleware(Options.Create(new BranchBoxOptions()));
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        context.Request.Method = method;
        var nextCalled = false;

        await middleware.InvokeAsync(context, _ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        return (nextCalled, context.Response.StatusCode);
    }
}
