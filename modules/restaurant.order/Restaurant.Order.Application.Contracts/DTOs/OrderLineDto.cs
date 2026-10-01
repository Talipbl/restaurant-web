using System;
using System.Collections.Generic;

namespace Restaurant.Order.Dtos
{
    public class OrderLineDto
    {
        public int Id { get; set; }

        public Guid ProductVariantId { get; set; }

        /// <summary>Satırın gösterim adı; KDS/POS'un ayrı ürün lookup çağrısı yapmasına gerek kalmaması için ürün ve varyanttan oluşturulur.</summary>
        public string? ProductVariantName { get; set; }

        /// <summary>Ürün ailesinin adı.</summary>
        public string? ProductName { get; set; }

        /// <summary>Satılan varyantın stok davranışı.</summary>
        public int? StockMode { get; set; }

        public decimal Quantity { get; set; }

        public decimal UnitPrice { get; set; }

        /// <summary>bkz. REST-183 - seçili modifier opsiyonlarının (adet başına) ExtraCharge toplamı, donuk.</summary>
        public decimal ModifierChargeAmount { get; set; }

        public List<OrderLineModifierSelectionDto> SelectedModifiers { get; set; } = new();

        /// <summary>
        /// Satış anında donmuş birim maliyet - hesaplanmamışsa null (0 ile karıştırılmamalı).
        /// </summary>
        public decimal? UnitCost { get; set; }

        /// <summary>bkz. REST-204 - sipariş toplamına uygulanan indirimden bu satıra pro-rata düşen pay.</summary>
        public decimal DiscountAmount { get; set; }

        /// <summary>bkz. REST-185 - bu satıra o an uygulanmış kampanyanın Id'si (varsa; manuel indirimde null).</summary>
        public Guid? CampaignId { get; set; }

        public decimal LineTotal { get; set; }

        /// <summary>bkz. REST-181 - satır oluşturulduğunda donmuş KDV oranı yüzdesi.</summary>
        public decimal TaxRate { get; set; }

        /// <summary>bkz. REST-181 - LineTotal (brüt) içinden ayrıştırılan KDV payı.</summary>
        public decimal TaxAmount { get; set; }

        public OrderLineStatus Status { get; set; }

        public DateTime? FiredAt { get; set; }

        public DateTime? PreparationStartedAt { get; set; }

        public WasteReason? WasteReason { get; set; }

        public string? WasteReasonNote { get; set; }
    }

    /// <summary>bkz. REST-183 - satır eklenirken donmuş modifier seçimi (Name/ExtraCharge o anki değerlerinden kopyalanmış).</summary>
    public class OrderLineModifierSelectionDto
    {
        public Guid ModifierGroupId { get; set; }

        public Guid ModifierOptionId { get; set; }

        public string Name { get; set; }

        public decimal ExtraCharge { get; set; }
    }
}
