using System;
using System.Collections.Generic;
using Restaurant.Shared.Features;

namespace Restaurant.Web.Services.Dtos;

/// <summary>
/// Kiracının hangi kotaları (quota) kullanıp kullanmadığını gösteren DTO.
/// </summary>
public class TenantQuotaUsageDto
{
    public Guid TenantId { get; set; }

    public string TenantName { get; set; } = string.Empty;

    public List<QuotaUsageItemDto> Quotas { get; set; } = new();
}

/// <summary>
/// Tek bir kotanın kullanım/limit durumu.
/// </summary>
public class QuotaUsageItemDto
{
    public string FeatureName { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public int CurrentCount { get; set; }

    /// <summary>QuotaFeatures.Unlimited (-1) ise sınır yok.</summary>
    public int Limit { get; set; }

    public bool IsUnlimited => Limit == QuotaFeatures.Unlimited;

    /// <summary>
    /// Kota sınırına ulaşıldı mı? (Limit yoksa false döner.)
    /// Bu durum true ise, kiracı bir sonraki işlemi yapamaz.
    /// </summary>
    public bool IsAtLimit => !IsUnlimited && CurrentCount >= Limit;
}
