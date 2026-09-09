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
}
