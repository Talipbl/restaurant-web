namespace Restaurant.Shared.Dtos
{
    /// <summary>bkz. REST-272 - işletme/fatura adresi. Boş alanlar "verilmedi" anlamına gelir.</summary>
    public class AddressDto
    {
        public string Country { get; set; } = string.Empty;

        public string City { get; set; } = string.Empty;

        public string District { get; set; } = string.Empty;

        public string Line { get; set; } = string.Empty;

        public string PostalCode { get; set; } = string.Empty;
    }
}
