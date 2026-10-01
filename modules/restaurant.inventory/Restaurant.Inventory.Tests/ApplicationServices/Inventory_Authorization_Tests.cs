using System;
using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Restaurant.Inventory.Permissions;
using Restaurant.Inventory.Services;
using Shouldly;
using Xunit;

namespace Restaurant.Inventory.Tests.ApplicationServices;

/// <summary>
/// InventoryPermissions.Ingredients içinde Create/Update/Delete/Activate/Deactivate/View izinleri
/// tanımlı; bunlara karşılık gelen IngredientAppService metotlarının [Authorize] attribute'una
/// sahip olduğunu doğrular.
/// </summary>
public class IngredientAppService_Authorization_Tests
{
    [Theory]
    [InlineData(nameof(IngredientAppService.CreateAsync), InventoryPermissions.Ingredients.Create)]
    [InlineData(nameof(IngredientAppService.UpdateAsync), InventoryPermissions.Ingredients.Update)]
    [InlineData(nameof(IngredientAppService.DeleteAsync), InventoryPermissions.Ingredients.Delete)]
    [InlineData(nameof(IngredientAppService.ActivateAsync), InventoryPermissions.Ingredients.Activate)]
    [InlineData(nameof(IngredientAppService.DeactivateAsync), InventoryPermissions.Ingredients.Deactivate)]
    public void IngredientAppService_Mutating_Method_Should_Require_Authorization(string methodName, string expectedPolicy)
    {
        var method = typeof(IngredientAppService).GetMethod(methodName);
        method.ShouldNotBeNull($"IngredientAppService.{methodName} bulunamadı.");

        var authorizeAttribute = method!.GetCustomAttribute<AuthorizeAttribute>();

        authorizeAttribute.ShouldNotBeNull(
            $"IngredientAppService.{methodName} bir [Authorize] attribute'una sahip değil. Beklenen policy: '{expectedPolicy}'.");

        authorizeAttribute!.Policy.ShouldBe(
            expectedPolicy,
            $"IngredientAppService.{methodName} '{authorizeAttribute.Policy}' policy'sini kullanıyor, beklenen '{expectedPolicy}'.");
    }

    /// <summary>
    /// GetAsync/GetListAsync/GetLowStockListAsync ortak Ingredients.View politikasıyla korunuyor
    /// (bkz. REST-73: kritik stok listesine yetkisiz kullanıcı erişemesin).
    /// </summary>
    [Theory]
    [InlineData(nameof(IngredientAppService.GetAsync), InventoryPermissions.Ingredients.View)]
    [InlineData(nameof(IngredientAppService.GetListAsync), InventoryPermissions.Ingredients.View)]
    [InlineData(nameof(IngredientAppService.GetLowStockListAsync), InventoryPermissions.Ingredients.View)]
    public void IngredientAppService_Read_Method_Should_Require_Authorization(string methodName, string expectedPolicy)
    {
        var method = typeof(IngredientAppService).GetMethod(methodName);
        method.ShouldNotBeNull($"IngredientAppService.{methodName} bulunamadı.");

        var authorizeAttribute = method!.GetCustomAttribute<AuthorizeAttribute>();

        authorizeAttribute.ShouldNotBeNull(
            $"IngredientAppService.{methodName} bir [Authorize] attribute'una sahip değil. Beklenen policy: '{expectedPolicy}'.");

        authorizeAttribute!.Policy.ShouldBe(
            expectedPolicy,
            $"IngredientAppService.{methodName} '{authorizeAttribute.Policy}' policy'sini kullanıyor, beklenen '{expectedPolicy}'.");
    }
}

/// <summary>
/// InventorySettingsAppService metotlarının InventoryPermissions.Settings.Manage policy'siyle
/// korunduğunu doğrular (bkz. REST-74: negatif stok izni/varsayılan fire oranı ayarları).
/// </summary>
public class InventorySettingsAppService_Authorization_Tests
{
    [Theory]
    [InlineData(nameof(InventorySettingsAppService.GetAsync), InventoryPermissions.Settings.Manage)]
    [InlineData(nameof(InventorySettingsAppService.UpdateAsync), InventoryPermissions.Settings.Manage)]
    public void InventorySettingsAppService_Method_Should_Require_Authorization(string methodName, string expectedPolicy)
    {
        var method = typeof(InventorySettingsAppService).GetMethod(methodName);
        method.ShouldNotBeNull($"InventorySettingsAppService.{methodName} bulunamadı.");

        var authorizeAttribute = method!.GetCustomAttribute<AuthorizeAttribute>();

        authorizeAttribute.ShouldNotBeNull(
            $"InventorySettingsAppService.{methodName} bir [Authorize] attribute'una sahip değil. Beklenen policy: '{expectedPolicy}'.");

        authorizeAttribute!.Policy.ShouldBe(
            expectedPolicy,
            $"InventorySettingsAppService.{methodName} '{authorizeAttribute.Policy}' policy'sini kullanıyor, beklenen '{expectedPolicy}'.");
    }
}

/// <summary>
/// SupplierAppService için mutasyon metotlarının InventoryPermissions.Suppliers policy'leriyle
/// korunduğunu doğrular.
/// </summary>
public class SupplierAppService_Authorization_Tests
{
    [Theory]
    [InlineData(nameof(SupplierAppService.CreateAsync), InventoryPermissions.Suppliers.Create)]
    [InlineData(nameof(SupplierAppService.UpdateAsync), InventoryPermissions.Suppliers.Update)]
    [InlineData(nameof(SupplierAppService.DeleteAsync), InventoryPermissions.Suppliers.Delete)]
    [InlineData(nameof(SupplierAppService.ActivateAsync), InventoryPermissions.Suppliers.Activate)]
    [InlineData(nameof(SupplierAppService.DeactivateAsync), InventoryPermissions.Suppliers.Deactivate)]
    public void SupplierAppService_Mutating_Method_Should_Require_Authorization(string methodName, string expectedPolicy)
    {
        var method = typeof(SupplierAppService).GetMethod(methodName);
        method.ShouldNotBeNull($"SupplierAppService.{methodName} bulunamadı.");

        var authorizeAttribute = method!.GetCustomAttribute<AuthorizeAttribute>();

        authorizeAttribute.ShouldNotBeNull(
            $"SupplierAppService.{methodName} bir [Authorize] attribute'una sahip değil. Beklenen policy: '{expectedPolicy}'.");

        authorizeAttribute!.Policy.ShouldBe(
            expectedPolicy,
            $"SupplierAppService.{methodName} '{authorizeAttribute.Policy}' policy'sini kullanıyor, beklenen '{expectedPolicy}'.");
    }
}
