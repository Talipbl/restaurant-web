using System;
using System.Collections.Generic;

namespace Restaurant.Inventory.Dtos.OrderSuggestionDtos
{
    /// <summary>bkz. REST-145. Bir malzeme için otomatik sipariş önerisi - kalıcı bir kayıt değil, her istekte yeniden hesaplanır.</summary>
    public class OrderSuggestionDto
    {
        public Guid IngredientDefinitionId { get; set; }

        public string IngredientName { get; set; }

        public string IngredientCode { get; set; }

        public string BaseUnitCode { get; set; }

        /// <summary>
        /// Bu öneri satırında seçilebilen alış birimleri ve base unit karşılıkları.
        /// İstemcinin ayrıca malzeme listesi çekmesine gerek kalmaması için öneriyle birlikte döner.
        /// </summary>
        public List<OrderSuggestionPurchaseUnitDto> AllowedPurchaseUnits { get; set; } = new();

        public decimal CurrentStock { get; set; }

        public decimal ReorderPoint { get; set; }

        public decimal? TargetStockLevel { get; set; }

        /// <summary>Son ConsumptionLookbackDays gündeki günlük ortalama tüketim (base unit/gün).</summary>
        public decimal DailyConsumptionRate { get; set; }

        /// <summary>Kullanılan tedarik süresi (Ingredient.LeadTimeDays veya varsayılan).</summary>
        public int LeadTimeDays { get; set; }

        /// <summary>Ingredient.LeadTimeDays tanımsız olduğu için varsayılan değer mi kullanıldı.</summary>
        public bool UsedDefaultLeadTime { get; set; }

        /// <summary>Yuvarlama öncesi, base unit cinsinden ham öneri miktarı.</summary>
        public decimal SuggestedBaseQuantity { get; set; }

        public string PurchaseUnitCode { get; set; }

        /// <summary>Alış birimine çevrilip yukarı yuvarlanmış ve minimum sipariş miktarına göre yükseltilmiş öneri miktarı.</summary>
        public decimal SuggestedPurchaseQuantity { get; set; }

        /// <summary>SuggestedPurchaseQuantity'nin base unit karşılığı - yuvarlamadan ne kadar fazla alındığını gösterir.</summary>
        public decimal BaseUnitEquivalentAfterRounding { get; set; }

        public Guid? SupplierId { get; set; }

        public string? SupplierTitle { get; set; }

        /// <summary>Alış birimi başına fiyat, KDV hariç - tedarikçi bulunamadıysa null.</summary>
        public decimal? UnitPrice { get; set; }

        public decimal? TaxRate { get; set; }

        public string? Currency { get; set; }

        public decimal? MinimumOrderQuantity { get; set; }

        /// <summary>bkz. OrderSuggestionSupplierSelectionReason (1=Tercih Edilen, 2=En Ucuz, 3=Tercih Edilenin Fiyatı Yok, 4=Hiç Fiyat Yok).</summary>
        public int SelectionReason { get; set; }
    }
}
