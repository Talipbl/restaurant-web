using System;
using System.Collections.Generic;

namespace Restaurant.Web.Services.Dtos;

/// <summary>bkz. IHostModuleAdoptionAppService - host'un TEK bir kiracı için gördüğü modül durumu.</summary>
public class TenantModuleAdoptionDto
{
    public Guid TenantId { get; set; }

    public string TenantName { get; set; } = string.Empty;

    public List<ModuleAdoptionItemDto> Modules { get; set; } = new();
}

/// <summary>Tek bir modülün (feature) o kiracıdaki açık/kapalı durumu.</summary>
public class ModuleAdoptionItemDto
{
    /// <summary>bkz. InventoryFeatures/OrderFeatures/RecipeFeatures - ör. "Restaurant.Inventory".</summary>
    public string FeatureName { get; set; } = string.Empty;

    /// <summary>Yerelleştirilmiş görünen ad (ör. "Stok Yönetimi").</summary>
    public string DisplayName { get; set; } = string.Empty;

    public bool IsEnabled { get; set; }
}
