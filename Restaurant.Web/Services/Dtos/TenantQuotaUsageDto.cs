using System;
using System.Collections.Generic;
using Restaurant.Shared.Features;

namespace Restaurant.Web.Services.Dtos;

/// <summary>bkz. REST-265 sonrası - host'un TEK bir kiracı için gördüğü kota tablosu.</summary>
public class TenantQuotaUsageDto
{
    public Guid TenantId { get; set; }

    public string TenantName { get; set; } = string.Empty;

    public List<QuotaUsageItemDto> Quotas { get; set; } = new();
}

/// <summary>
/// Tek bir kotanın kullanım/limit durumu. Hesaplanmış alanlar (IsUnlimited/IsAtLimit) burada
/// TÜRETİLİR - servis tarafında tekrar edilmez, böylece "sınırsız" yorumu (QuotaFeatures.Unlimited)
/// TEK bir yerde kalır (bkz. QuotaGuard.EnsureNotExceededAsync İLE AYNI karşılaştırma).
/// </summary>
public class QuotaUsageItemDto
{
    /// <summary>bkz. QuotaFeatures - ör. "Restaurant.Quotas.MaxProducts".</summary>
    public string FeatureName { get; set; } = string.Empty;

    /// <summary>Yerelleştirilmiş görünen ad (ör. "Azami Ürün Sayısı").</summary>
    public string DisplayName { get; set; } = string.Empty;

    public int CurrentCount { get; set; }

    /// <summary>QuotaFeatures.Unlimited (-1) ise sınır yok.</summary>
    public int Limit { get; set; }

    public bool IsUnlimited => Limit == QuotaFeatures.Unlimited;

    /// <summary>bkz. QuotaGuard - zorlama tarafı da AYNI şekilde "currentCount >= limit" ile reddeder,
    /// yani bu true ise kiracı bir sonraki kaydı OLUŞTURAMAZ.</summary>
    public bool IsAtLimit => !IsUnlimited && CurrentCount >= Limit;
}
