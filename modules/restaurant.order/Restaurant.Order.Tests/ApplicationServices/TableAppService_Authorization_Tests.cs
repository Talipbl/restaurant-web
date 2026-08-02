using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Restaurant.Order.Services;
using Shouldly;
using Xunit;

namespace Restaurant.Order.Tests.ApplicationServices;

/// <summary>
/// OrderPermissions.Tables içinde View/Create/Update/Delete izinleri tanımlı; bunlara karşılık
/// gelen TableAppService metotlarının [Authorize] attribute'una sahip olduğunu doğrular
/// (bkz. OrderAppService_Authorization_Tests - aynı desen).
/// </summary>
public class TableAppService_Authorization_Tests
{
    [Theory]
    [InlineData(nameof(TableAppService.GetAsync), OrderPermissions.Tables.View)]
    [InlineData(nameof(TableAppService.GetListAsync), OrderPermissions.Tables.View)]
    [InlineData(nameof(TableAppService.CreateAsync), OrderPermissions.Tables.Create)]
    [InlineData(nameof(TableAppService.UpdateAsync), OrderPermissions.Tables.Update)]
    [InlineData(nameof(TableAppService.DeleteAsync), OrderPermissions.Tables.Delete)]
    public void TableAppService_Method_Should_Require_Authorization(string methodName, string expectedPolicy)
    {
        var method = typeof(TableAppService).GetMethod(methodName);
        method.ShouldNotBeNull($"TableAppService.{methodName} bulunamadı.");

        var authorizeAttribute = method!.GetCustomAttribute<AuthorizeAttribute>();

        authorizeAttribute.ShouldNotBeNull(
            $"TableAppService.{methodName} bir [Authorize] attribute'una sahip değil. Beklenen policy: '{expectedPolicy}'.");

        authorizeAttribute!.Policy.ShouldBe(
            expectedPolicy,
            $"TableAppService.{methodName} '{authorizeAttribute.Policy}' policy'sini kullanıyor, beklenen '{expectedPolicy}'.");
    }
}
