using Restaurant.Products.Constants;
using Restaurant.Products.Enums;
using System;
using System.Collections.Generic;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// Bir ürünün satılabilir, fiyatlandırılabilir ve stoklanabilir somut birimini temsil eder. Her ürünün en az bir varyantı bulunmalıdır.
    /// </summary>
    public class ProductVariant : FullAuditedAggregateRoot<Guid>, IMultiTenant
    {
        public Guid ProductId { get; private set; }

        /// <summary>Varyant adı (ör. "Küçük", "Orta", "Büyük"). Tek varyantlı ürünlerde boş kalabilir.</summary>
        public string? Name { get; private set; }

        /// <summary>Varyantın SKU kodu. Tenant sınırları içinde benzersizdir.</summary>
        public string Code { get; private set; }

        /// <summary>Varyantın varsayılan satış fiyatı.</summary>
        public decimal Price { get; private set; }

        public string Currency { get; private set; }

        /// <summary>Birim (adet, porsiyon vs.)</summary>
        public string Unit { get; private set; }

        /// <summary>Satış anında stoktan nasıl düşüleceğini belirler (reçete, doğrudan hammadde veya stoksuz).</summary>
        public ProductStockMode StockMode { get; private set; }

        /// <summary>Doğrudan stok bağlantısı modunda düşülecek stok kalemi tanımı.</summary>
        public Guid? StockIngredientDefinitionId { get; private set; }

        /// <summary>Doğrudan stok bağlantısı modunda satış başına düşülecek miktar.</summary>
        public decimal? StockQuantity { get; private set; }

        /// <summary>Doğrudan stok bağlantısı modundaki miktar birimi.</summary>
        public string? StockUnitCode { get; private set; }

        public bool IsActive { get; private set; }

        public int DisplayOrder { get; private set; }

        /// <summary>Bu ürünün varsayılan varyantı olup olmadığını belirtir.</summary>
        public bool IsDefault { get; private set; }

        /// <summary>
        /// Varyantın ait olduğu gelir merkezini (bar, mutfak vb.) temsil eder. Boş bırakılırsa atanmamış olarak kabul edilir.
        /// </summary>
        public Guid? DepartmentId { get; private set; }

        public Guid? TenantId { get; set; }

        /// <summary>
        /// Bu varyantın şube bazlı satış ve maliyet kayıtları.
        /// </summary>
        public virtual List<ProductOrganizationUnit> ProductOrganizationUnits { get; private set; } = new();

        protected ProductVariant() { }

        public ProductVariant(
            Guid id,
            Guid productId,
            string? name,
            string code,
            decimal price,
            string unit,
            string currency,
            bool isDefault
        ) : base(id)
        {
            ProductId = productId;
            SetName(name);
            SetCode(code);
            SetPrice(price, currency);
            SetUnit(unit);
            IsDefault = isDefault;

            IsActive = true;
            DisplayOrder = 0;
            StockMode = ProductStockMode.Recipe;
        }

        public void SetName(string? name)
        {
            if (!string.IsNullOrWhiteSpace(name) && name.Length > ProductConsts.MaxNameLength)
            {
                throw new ArgumentException($"Name cannot exceed {ProductConsts.MaxNameLength} characters");
            }
            Name = name;
        }

        public void SetCode(string code)
        {
            Code = Check.NotNullOrWhiteSpace(code, nameof(code), ProductConsts.MaxCodeLength);
        }

        public void SetPrice(decimal price, string? currency = null)
        {
            if (price < 0)
                throw new ArgumentException("Price cannot be negative");

            Price = price;

            if (!string.IsNullOrWhiteSpace(currency))
            {
                Currency = currency;
            }
        }

        public void SetUnit(string unit)
        {
            Unit = Check.NotNullOrWhiteSpace(unit, nameof(unit), ProductConsts.MaxUnitLength);
        }

        /// <summary>Stok düşüm modunu ve doğrudan bağlantı parametrelerini belirler. Doğrudan bağlantı seçildiğinde hammadde, miktar ve birim zorunludur.</summary>
        public void SetStockMode(
            ProductStockMode stockMode,
            Guid? ingredientDefinitionId,
            decimal? quantity,
            string? unitCode)
        {
            if (stockMode == ProductStockMode.DirectStockLink)
            {
                if (!ingredientDefinitionId.HasValue)
                {
                    throw new BusinessException(ProductErrorCodes.DirectStockLinkRequiresIngredientDefinition);
                }

                if (!quantity.HasValue || quantity.Value <= 0)
                {
                    throw new BusinessException(ProductErrorCodes.DirectStockLinkRequiresQuantity);
                }

                if (string.IsNullOrWhiteSpace(unitCode))
                {
                    throw new BusinessException(ProductErrorCodes.DirectStockLinkRequiresUnitCode);
                }

                StockMode = stockMode;
                StockIngredientDefinitionId = ingredientDefinitionId;
                StockQuantity = quantity;
                StockUnitCode = unitCode;
            }
            else
            {
                if (ingredientDefinitionId.HasValue || quantity.HasValue || !string.IsNullOrWhiteSpace(unitCode))
                {
                    throw new BusinessException(ProductErrorCodes.NonDirectStockLinkCannotHaveStockFields);
                }

                StockMode = stockMode;
                StockIngredientDefinitionId = null;
                StockQuantity = null;
                StockUnitCode = null;
            }
        }

        public void SetDisplayOrder(int order)
        {
            DisplayOrder = order;
        }

        /// <summary>Varyantın ait olduğu departmanı belirler.</summary>
        public void SetDepartment(Guid? departmentId)
        {
            DepartmentId = departmentId;
        }

        public void Activate()
        {
            IsActive = true;
        }

        public void Deactivate()
        {
            IsActive = false;
        }

        internal void MarkAsDefault()
        {
            IsDefault = true;
        }

        internal void ClearDefault()
        {
            IsDefault = false;
        }
    }
}
