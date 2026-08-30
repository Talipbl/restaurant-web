using System;
using Restaurant.Shared.Enums;

namespace Restaurant.Shared.Dtos
{
    /// <summary>
    /// bkz. REST-272 - host admin kiracı listesi için özet satır.
    ///
    /// Kiracının ADI burada YOKTUR: o bilgi AbpTenants'ta yaşıyor ve Shared modülü
    /// TenantManagement'a bağımlı değil. Ön yüz (FED-176) bu listeyi kendi kiracı listesiyle
    /// TenantId üzerinden birleştirir - yalnızca bir kolon için modüller arası yeni bir
    /// bağımlılık büyütmüyoruz.
    /// </summary>
    public class TenantProfileListItemDto
    {
        public Guid Id { get; set; }

        public Guid? TenantId { get; set; }

        public string? ContactFullName { get; set; }

        public string? ContactPhone { get; set; }

        public string? ContactEmail { get; set; }

        public string? LegalName { get; set; }

        public BusinessType? BusinessType { get; set; }

        public string City { get; set; } = string.Empty;

        public int CompletionPercentage { get; set; }
    }
}
