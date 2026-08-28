using System;

namespace Restaurant.Products.Dtos
{
    /// <summary>bkz. REST-222 - VariantDepartmentDto (REST-219) İLE AYNI cross-module desen. Product.CategoryId ZORUNLU (Guid.Empty kabul edilmez), bu yüzden Department'ın AKSİNE CategoryId/CategoryName burada HİÇBİR ZAMAN null değildir.</summary>
    public class VariantCategoryDto
    {
        public Guid ProductVariantId { get; set; }

        public Guid CategoryId { get; set; }

        public string CategoryName { get; set; } = string.Empty;
    }
}
