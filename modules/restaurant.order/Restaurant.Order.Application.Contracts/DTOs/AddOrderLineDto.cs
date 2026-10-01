using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Order.Dtos
{
    /// <summary>
    /// bkz. REST-180 - UnitPrice ARTIK YOK: birim fiyat istemciden gelmez, sunucu HER ZAMAN
    /// siparişin kendi şube+kanalından (ProductVariantPrice fallback zinciri) çözer ve donar
    /// (bkz. OrderManager.AddLineAsync) - UnitCost/TaxRate ile AYNI desen.
    /// </summary>
    public class AddOrderLineDto
    {
        [Required]
        public Guid ProductVariantId { get; set; }

        [Required]
        [Range(0.0001, double.MaxValue)]
        public decimal Quantity { get; set; }

        /// <summary>bkz. REST-183 - seçili modifier opsiyonları (opsiyonel). Doğrulama/fiyat/reçete etkisi sunucuda çözülür.</summary>
        public List<Guid> SelectedModifierOptionIds { get; set; } = new();
    }
}
