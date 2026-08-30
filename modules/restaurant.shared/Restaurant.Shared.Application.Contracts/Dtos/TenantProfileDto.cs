using System;
using Restaurant.Shared.Enums;

namespace Restaurant.Shared.Dtos
{
    /// <summary>bkz. REST-272 - kiracının işletme profilinin tamamı.</summary>
    public class TenantProfileDto
    {
        public Guid Id { get; set; }

        public Guid? TenantId { get; set; }

        /* Yetkili kişi */

        public string? ContactFullName { get; set; }

        public string? ContactTitle { get; set; }

        public string? ContactEmail { get; set; }

        /// <summary>E.164 biçiminde (ör. +905321112233).</summary>
        public string? ContactPhone { get; set; }

        public DateTime? ContactEmailVerifiedAt { get; set; }

        /* Firma / legal */

        public string? LegalName { get; set; }

        public LegalEntityType? LegalEntityType { get; set; }

        public string? TaxOffice { get; set; }

        public string? TaxNumber { get; set; }

        public string? MersisNo { get; set; }

        /* Adresler */

        public AddressDto BusinessAddress { get; set; } = new();

        /// <summary>Boş olabilir; bu durumda fatura adresi işletme adresidir.</summary>
        public AddressDto BillingAddress { get; set; } = new();

        /* İşletme */

        public BusinessType? BusinessType { get; set; }

        public TenantServiceTypes ServiceTypes { get; set; }

        public int? SeatCapacity { get; set; }

        public int? BranchCount { get; set; }

        public EmployeeRange? EmployeeRange { get; set; }

        /* Fatura */

        public string? BillingEmail { get; set; }

        public bool IsEInvoiceTaxpayer { get; set; }

        /* Kanallar */

        public string? Website { get; set; }

        public string? InstagramHandle { get; set; }

        /* Sözleşme / KVKK onayı (REST-273) */

        /// <summary>Kabul edilen metnin sürümü. Null ise henüz onay verilmemiştir.</summary>
        public string? TermsVersion { get; set; }

        public DateTime? TermsAcceptedAt { get; set; }

        public Guid? TermsAcceptedByUserId { get; set; }

        /// <summary>Ayrı ve isteğe bağlı; varsayılanı kapalı.</summary>
        public bool MarketingConsent { get; set; }

        /* Hesaplanmış - profil tamamlama kartı (FED-175) bunları kullanır. */

        public int CompletionPercentage { get; set; }

        public bool IsContactComplete { get; set; }

        public bool IsCompanyComplete { get; set; }

        public bool IsBusinessComplete { get; set; }

        public bool IsBillingComplete { get; set; }
    }
}
