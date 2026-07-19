using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Restaurant.Shared.Permissions;
using Restaurant.Shared.Samples;
using Shouldly;
using Xunit;

namespace Restaurant.Shared.Tests.ApplicationServices;

/// <summary>
/// SharedPermissions.OrganizationUnits içinde Create/Edit/Delete/ManageUsers/ViewAll izinleri
/// tanımlı, ancak OrganizationUnitAppService'teki HİÇBİR metotta [Authorize] uygulanmamış durumda.
/// Bu, modülün en kritik güvenlik yüzeyi (organizasyon birimi/şube yönetimi) olmasına rağmen
/// tamamen korumasız olduğu anlamına geliyor.
/// Bu testler şu anki kodda TAMAMI FAIL verir.
/// </summary>
public class OrganizationUnitAppService_Authorization_Tests
{
    [Theory]
    [InlineData(nameof(OrganizationUnitAppService.CreateAsync), SharedPermissions.OrganizationUnits.Create)]
    [InlineData(nameof(OrganizationUnitAppService.UpdateAsync), SharedPermissions.OrganizationUnits.Edit)]
    [InlineData(nameof(OrganizationUnitAppService.DeleteAsync), SharedPermissions.OrganizationUnits.Delete)]
    [InlineData(nameof(OrganizationUnitAppService.MoveAsync), SharedPermissions.OrganizationUnits.Edit)]
    [InlineData(nameof(OrganizationUnitAppService.AddUserAsync), SharedPermissions.OrganizationUnits.ManageUsers)]
    [InlineData(nameof(OrganizationUnitAppService.RemoveUserAsync), SharedPermissions.OrganizationUnits.ManageUsers)]
    public void OrganizationUnitAppService_Mutating_Method_Should_Require_Authorization(string methodName, string expectedPolicy)
    {
        var method = typeof(OrganizationUnitAppService).GetMethod(methodName);
        method.ShouldNotBeNull($"OrganizationUnitAppService.{methodName} bulunamadı.");

        var authorizeAttribute = method!.GetCustomAttribute<AuthorizeAttribute>();

        authorizeAttribute.ShouldNotBeNull(
            $"OrganizationUnitAppService.{methodName} bir [Authorize] attribute'una sahip değil. Beklenen policy: '{expectedPolicy}'.");

        authorizeAttribute!.Policy.ShouldBe(
            expectedPolicy,
            $"OrganizationUnitAppService.{methodName} '{authorizeAttribute.Policy}' policy'sini kullanıyor, beklenen '{expectedPolicy}'.");
    }
}
