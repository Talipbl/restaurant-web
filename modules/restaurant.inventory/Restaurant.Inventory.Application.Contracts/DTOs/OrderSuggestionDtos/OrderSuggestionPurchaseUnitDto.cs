namespace Restaurant.Inventory.Dtos.OrderSuggestionDtos
{
    /// <summary>Bir öneri satırında kullanılabilecek alış birimi.</summary>
    public class OrderSuggestionPurchaseUnitDto
    {
        public string Code { get; set; } = string.Empty;

        public string Label { get; set; } = string.Empty;

        /// <summary>Bu alış biriminin bir adedindeki base unit miktarı.</summary>
        public decimal ConversionFactor { get; set; }
    }
}
