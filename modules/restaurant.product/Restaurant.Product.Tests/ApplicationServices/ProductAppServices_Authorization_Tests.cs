using System;
using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Restaurant.Products.Permissions;
using Restaurant.Products.Services;
using Shouldly;
using Xunit;

namespace Restaurant.Products.Tests.ApplicationServices;

/// <summary>
/// ProductPermissions içinde Products/ProductCategories için Create/Update/Delete izinleri
/// tanımlı, ancak ProductsAppService ve ProductCategoryAppService'teki mutasyon metotlarının
/// büyük kısmında [Authorize] hiç uygulanmamış durumda (tek istisna: ProductCategoryAppService.CreateAsync).
/// Bu testler izin tanımlarının gerçekten AppService metotlarına bağlandığını doğruluyor.
/// Activate/Deactivate için ayrı bir izin tanımlanmadığından, konvansiyon olarak
/// "Update" izniyle korunmaları bekleniyor.
///
/// Şu anki kodda bu testlerin çoğu FAIL verir; bu, önceki kod incelemesinde tespit edilen
/// "yetkilendirme neredeyse hiç uygulanmamış" bulgusunu somutlaştırıyor.
/// </summary>
public class ProductAppServices_Authorization_Tests
{
    [Theory]
    [InlineData(nameof(ProductsAppService.CreateAsync), ProductPermissions.Products.Create)]
    [InlineData(nameof(ProductsAppService.UpdateAsync), ProductPermissions.Products.Update)]
    [InlineData(nameof(ProductsAppService.DeleteAsync), ProductPermissions.Products.Delete)]
    [InlineData(nameof(ProductsAppService.ActivateAsync), ProductPermissions.Products.Update)]
    [InlineData(nameof(ProductsAppService.DeactivateAsync), ProductPermissions.Products.Update)]
    [InlineData(nameof(ProductsAppService.GetCostHistoryAsync), ProductPermissions.Products.ViewCostHistory)]
    public void ProductsAppService_Mutating_Method_Should_Require_Authorization(string methodName, string expectedPolicy)
    {
        AssertMethodIsAuthorized(typeof(ProductsAppService), methodName, expectedPolicy);
    }

    [Theory]
    [InlineData(nameof(ProductCategoryAppService.CreateAsync), ProductPermissions.ProductCategories.Create)]
    [InlineData(nameof(ProductCategoryAppService.UpdateAsync), ProductPermissions.ProductCategories.Update)]
    [InlineData(nameof(ProductCategoryAppService.DeleteAsync), ProductPermissions.ProductCategories.Delete)]
    [InlineData(nameof(ProductCategoryAppService.ActivateAsync), ProductPermissions.ProductCategories.Update)]
    [InlineData(nameof(ProductCategoryAppService.DeactivateAsync), ProductPermissions.ProductCategories.Update)]
    public void ProductCategoryAppService_Mutating_Method_Should_Require_Authorization(string methodName, string expectedPolicy)
    {
        AssertMethodIsAuthorized(typeof(ProductCategoryAppService), methodName, expectedPolicy);
    }

    [Theory]
    [InlineData(nameof(ProductSettingsAppService.GetAsync), ProductPermissions.Settings.Manage)]
    [InlineData(nameof(ProductSettingsAppService.UpdateAsync), ProductPermissions.Settings.Manage)]
    public void ProductSettingsAppService_Method_Should_Require_Authorization(string methodName, string expectedPolicy)
    {
        AssertMethodIsAuthorized(typeof(ProductSettingsAppService), methodName, expectedPolicy);
    }

    /// <summary>bkz. REST-218</summary>
    [Theory]
    [InlineData(nameof(DepartmentAppService.CreateAsync), ProductPermissions.Departments.Create)]
    [InlineData(nameof(DepartmentAppService.UpdateAsync), ProductPermissions.Departments.Update)]
    [InlineData(nameof(DepartmentAppService.DeleteAsync), ProductPermissions.Departments.Delete)]
    [InlineData(nameof(DepartmentAppService.ActivateAsync), ProductPermissions.Departments.Update)]
    [InlineData(nameof(DepartmentAppService.DeactivateAsync), ProductPermissions.Departments.Update)]
    public void DepartmentAppService_Mutating_Method_Should_Require_Authorization(string methodName, string expectedPolicy)
    {
        AssertMethodIsAuthorized(typeof(DepartmentAppService), methodName, expectedPolicy);
    }

    private static void AssertMethodIsAuthorized(Type type, string methodName, string expectedPolicy)
    {
        var method = type.GetMethod(methodName);
        method.ShouldNotBeNull($"{type.Name}.{methodName} bulunamadı.");

        var authorizeAttribute = method!.GetCustomAttribute<AuthorizeAttribute>();

        authorizeAttribute.ShouldNotBeNull(
            $"{type.Name}.{methodName} bir [Authorize] attribute'una sahip değil. Beklenen policy: '{expectedPolicy}'.");

        authorizeAttribute!.Policy.ShouldBe(
            expectedPolicy,
            $"{type.Name}.{methodName} '{authorizeAttribute.Policy}' policy'sini kullanıyor, beklenen '{expectedPolicy}'.");
    }
}
