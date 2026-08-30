using System;
using System.Collections.Generic;

namespace Restaurant.Web.Services.Dtos;

/// <summary>
/// Kiracının hangi modülleri (feature) kullanıp kullanmadığını gösteren DTO.
/// </summary>
public class TenantModuleAdoptionDto
{
    public Guid TenantId { get; set; }

    public string TenantName { get; set; } = string.Empty;

    public List<ModuleAdoptionItemDto> Modules { get; set; } = new();
}

/// <summary>
/// Tek bir modülün (feature) o kiracıdaki açık/kapalı durumu.
/// </summary>
public class ModuleAdoptionItemDto
{
    public string FeatureName { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public bool IsEnabled { get; set; }
}
