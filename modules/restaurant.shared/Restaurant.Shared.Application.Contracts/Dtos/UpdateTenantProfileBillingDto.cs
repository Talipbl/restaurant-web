namespace Restaurant.Shared.Dtos
{
    /// <summary>
    /// bkz. REST-272 - fatura bölümü. <see cref="BillingAddress"/> boş bırakılırsa fatura adresi
    /// olarak işletme adresi kullanılır.
    /// </summary>
    public class UpdateTenantProfileBillingDto
    {
        public string? BillingEmail { get; set; }

        public AddressDto? BillingAddress { get; set; }

        public bool IsEInvoiceTaxpayer { get; set; }
    }
}
