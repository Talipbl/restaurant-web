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
    /// Satılabilir ürün (menü öğesi). Tenant geneli katalog kaydı - hangi şubelerde
    /// satışa açık olduğu <see cref="ProductOrganizationUnit"/> ara tablosuyla yönetilir.
    /// </summary>
    public class Product : FullAuditedAggregateRoot<Guid>, IMultiTenant
    {
        /// <summary>
        /// Ürün adı
        /// </summary>
        public string Name { get; private set; }

        /// <summary>
        /// Ürün kodu / SKU
        /// </summary>
        public string Code { get; private set; }

        /// <summary>
        /// Açıklama
        /// </summary>
        public string? Description { get; private set; }

        /// <summary>
        /// Kategori (ProductCategory'ye referans)
        /// </summary>
        public Guid CategoryId { get; private set; }

        /// <summary>
        /// Satış fiyatı
        /// </summary>
        public decimal Price { get; private set; }

        /// <summary>
        /// Para birimi
        /// </summary>
        public string Currency { get; private set; }

        /// <summary>
        /// Birim (adet, porsiyon vs.)
        /// </summary>
        public string Unit { get; private set; }

        /// <summary>
        /// Görsel URL (opsiyonel)
        /// </summary>
        public string? ImageUrl { get; private set; }

        /// <summary>
        /// Menüde göster?
        /// </summary>
        public bool IsAvailableInMenu { get; private set; }

        /// <summary>
        /// Aktif mi?
        /// </summary>
        public bool IsActive { get; private set; }

        /// <summary>
        /// Sıralama (menüde gösterim için)
        /// </summary>
        public int DisplayOrder { get; private set; }

        /// <summary>bkz. REST-200 - satıldığında stoktan ne düşeceği. Varsayılan Recipe (mevcut davranış).</summary>
        public ProductStockMode StockMode { get; private set; }

        /// <summary>Yalnızca StockMode=DirectStockLink iken dolu - doğrudan düşülecek stok kalemi (tenant geneli tanım, Inventory modülünden).</summary>
        public Guid? StockIngredientDefinitionId { get; private set; }

        /// <summary>Yalnızca StockMode=DirectStockLink iken dolu - satış başına düşülecek miktar (ör. "Su 0,5 lt" için 0,5).</summary>
        public decimal? StockQuantity { get; private set; }

        /// <summary>Yalnızca StockMode=DirectStockLink iken dolu - StockQuantity'nin birimi (hedef tanımın base unit'i veya tanımlı bir dönüşüm birimi olmalı).</summary>
        public string? StockUnitCode { get; private set; }

        public Guid? TenantId { get; set; }

        /// <summary>
        /// Ürünün satışa açık olduğu şubeler (ara tablo). EF konfigürasyonu için
        /// bkz. ProductDbContextModelCreatingExtensions - bu ilişki YALNIZCA orada,
        /// tek bir yerde tanımlanmalı; aynı ProductId FK'sı için ikinci bir
        /// HasOne/HasMany çağrısı EF Core'un ayrı bir "shadow" ilişki (ör. ProductId1
        /// kolonu) üretmesine yol açar.
        /// </summary>
        public virtual List<ProductOrganizationUnit> ProductOrganizationUnits { get; private set; } = new();

        protected Product() { }

        public Product(
            Guid id,
            string name,
            string code,
            Guid categoryId,
            decimal price,
            string unit,
            string currency
        ) : base(id)
        {
            SetName(name);
            SetCode(code);
            SetCategory(categoryId);
            SetPrice(price, currency);
            SetUnit(unit);

            IsActive = true;
            IsAvailableInMenu = true;
            DisplayOrder = 0;
            StockMode = ProductStockMode.Recipe;
        }

        public void SetName(string name)
        {
            Name = Check.NotNullOrWhiteSpace(name, nameof(name), ProductConsts.MaxNameLength);
        }

        public void SetCode(string code)
        {
            Code = Check.NotNullOrWhiteSpace(code, nameof(code), ProductConsts.MaxCodeLength);
        }

        public void SetDescription(string? description)
        {
            if (!string.IsNullOrWhiteSpace(description) && description.Length > ProductConsts.MaxDescriptionLength)
            {
                throw new ArgumentException($"Description cannot exceed {ProductConsts.MaxDescriptionLength} characters");
            }
            Description = description;
        }

        public void SetCategory(Guid categoryId)
        {
            if (categoryId == Guid.Empty)
                throw new ArgumentException("Category cannot be empty");

            CategoryId = categoryId;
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

        /// <summary>
        /// bkz. REST-200 - stok modunu ve bağlantı alanlarını birlikte ayarlar. DirectStockLink
        /// için üç link alanı da (tanım/miktar/birim) ZORUNLUDUR; Recipe/None için üçü de
        /// BOŞ OLMAK ZORUNDADIR - link her zaman tek kalemlidir, ikinci bir malzeme/fire/alt
        /// reçete gerekiyorsa bu artık bir Recipe'dir. Hedef tanımın var olup olmadığı ve birim
        /// uyumu cross-module olduğundan (Inventory.IngredientDefinition) burada değil,
        /// Application katmanında doğrulanır.
        /// </summary>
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

        public void SetImageUrl(string? imageUrl)
        {
            ImageUrl = imageUrl;
        }

        public void SetDisplayOrder(int order)
        {
            DisplayOrder = order;
        }

        public void Activate()
        {
            IsActive = true;
        }

        public void Deactivate()
        {
            IsActive = false;
        }

        public void ShowInMenu()
        {
            IsAvailableInMenu = true;
        }

        public void HideFromMenu()
        {
            IsAvailableInMenu = false;
        }
    }
}
