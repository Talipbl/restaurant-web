using Restaurant.Shared.Enums;

namespace Restaurant.Shared.Dtos
{
    /// <summary>
    /// bkz. REST-272 - firma/legal bölümü. Vergi kimliği verilecekse
    /// <see cref="LegalEntityType"/> de verilmelidir: şahıs şirketinde TCKN, diğerlerinde VKN
    /// algoritmasıyla doğrulanır.
    /// </summary>
    public class UpdateTenantProfileCompanyDto
    {
        public string? LegalName { get; set; }

        public LegalEntityType? LegalEntityType { get; set; }

        public string? TaxOffice { get; set; }

        public string? TaxNumber { get; set; }

        public string? MersisNo { get; set; }

        public AddressDto? BusinessAddress { get; set; }
    }
}
