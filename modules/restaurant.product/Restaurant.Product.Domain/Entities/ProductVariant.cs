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
    /// bkz. REST-203 - Product'ın gerçek satılabilir/fiyatlı/stoklu birimi. Product ile AYNI ilişkiyi
    /// ProductOrganizationUnit'in Product ile kurduğu desende kurar: ayrı AggregateRoot, ayrı
    /// repository, ProductId modül içi plain Guid FK (bkz. Product.Variants navigation - EF
    /// konfigürasyonu için ProductDbContextModelCreatingExtensions'a bakınız; oradaki shadow-FK
    /// uyarısı burada da geçerli).
    ///
    /// Her Product'ın EN AZ BİR ProductVariant'ı olmak zorundadır (değişmez - bkz. ProductManager).
    /// Tek varyantlı ürünlerde (IsDefault=true, Name=null) UI varyant seçici göstermez - "varyantsız
    /// ürün" kullanıcı için görünmez bir kavram olarak kalır.
    /// </summary>
    public class ProductVariant : FullAuditedAggregateRoot<Guid>, IMultiTenant
    {
        public Guid ProductId { get; private set; }

        /// <summary>Varyant adı (ör. "Küçük"/"Orta"/"Büyük"). Tek varyantlı üründe null.</summary>
        public string? Name { get; private set; }

        /// <summary>Varyantın kendi SKU'su - tenant sınırları içinde benzersiz (Product.Code/Ingredient.Code ile aynı unique index deseni, ama KENDİ index kapsamında).</summary>
        public string Code { get; private set; }

        /// <summary>Satış fiyatı - bkz. Product.cs (REST-203 öncesi burada tutuluyordu).</summary>
        public decimal Price { get; private set; }

        public string Currency { get; private set; }

        /// <summary>Birim (adet, porsiyon vs.)</summary>
        public string Unit { get; private set; }

        /// <summary>bkz. REST-200 - satıldığında stoktan ne düşeceği. Varsayılan Recipe (mevcut davranış).</summary>
        public ProductStockMode StockMode { get; private set; }

        /// <summary>Yalnızca StockMode=DirectStockLink iken dolu - doğrudan düşülecek stok kalemi (tenant geneli tanım, Inventory modülünden).</summary>
        public Guid? StockIngredientDefinitionId { get; private set; }

        /// <summary>Yalnızca StockMode=DirectStockLink iken dolu - satış başına düşülecek miktar.</summary>
        public decimal? StockQuantity { get; private set; }

        /// <summary>Yalnızca StockMode=DirectStockLink iken dolu - StockQuantity'nin birimi.</summary>
        public string? StockUnitCode { get; private set; }

        public bool IsActive { get; private set; }

        public int DisplayOrder { get; private set; }

        /// <summary>Bu ürünün varsayılan (tek varyantlı ürünlerde UI'da görünmeyen) varyantı mı?</summary>
        public bool IsDefault { get; private set; }

        /// <summary>
        /// bkz. REST-218 - gelir merkezi (bar/mutfak/vb). Null = "atanmamış" (raporlarda ayrı
        /// grup, sessizce bir varsayılana düşürülmez - bkz. Department sınıf üstü açıklaması).
        /// Kombo (StockMode=Composite) varyantlar da DAHİL - bir kombo KENDİ departmanına yazılır,
        /// bileşenlerinin departmanlarından TÜRETİLMEZ/miras ALINMAZ (ProductComponent'ler
        /// yalnızca stok tüketimi içindir, gelir merkezi ataması değildir); bileşen bazlı dağılım
        /// istenirse bu raporlarda AYRI bir görünüm olarak ele alınmalı.
        /// </summary>
        public Guid? DepartmentId { get; private set; }

        public Guid? TenantId { get; set; }

        /// <summary>
        /// Bu varyantın satışa açık olduğu şubeler (ara tablo). EF konfigürasyonu için bkz.
        /// ProductDbContextModelCreatingExtensions - Product.ProductOrganizationUnits'in eski
        /// deseniyle AYNI: bu ilişki YALNIZCA burada tanımlanmalı, ProductOrganizationUnit
        /// tarafında ikinci bir HasOne/HasMany shadow FK'ya yol açar.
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

        /// <summary>bkz. Product.SetStockMode (REST-203 öncesi) - aynı yapısal kurallar. DirectStockLink için üç link alanı da ZORUNLUDUR; Recipe/None için üçü de BOŞ OLMAK ZORUNDADIR.</summary>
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

        /// <summary>bkz. REST-218 - departmanın var olup olmadığının doğrulanması (cross-entity) çağıran AppService'in işidir; bu metot yalnızca değeri set eder.</summary>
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
