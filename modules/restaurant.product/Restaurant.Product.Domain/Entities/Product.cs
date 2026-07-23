using Restaurant.Products.Constants;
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
        /// Maliyet (reçeteden hesaplanır, cache olarak tutulabilir)
        /// </summary>
        public decimal? Cost { get; private set; }

        /// <summary>
        /// Kar marjı (%) - hesaplanan değer
        /// </summary>
        public decimal? ProfitMarginPercentage
        {
            get
            {
                if (Cost.HasValue && Cost.Value > 0)
                {
                    return ((Price - Cost.Value) / Cost.Value) * 100;
                }
                return null;
            }
        }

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
            string unit = "pcs",
            string currency = "TRY"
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

        public void SetImageUrl(string? imageUrl)
        {
            ImageUrl = imageUrl;
        }

        public void SetDisplayOrder(int order)
        {
            DisplayOrder = order;
        }

        /// <summary>
        /// Maliyeti güncelle (reçete maliyeti hesaplandığında)
        /// </summary>
        public void UpdateCost(decimal cost)
        {
            if (cost < 0)
                throw new ArgumentException("Cost cannot be negative");

            Cost = cost;
        }

        /// <summary>
        /// Maliyeti bilinmez duruma getir (ör. ürüne bağlı son reçete silindiğinde).
        /// 0 ile karıştırılmamalı: 0 "ücretsiz" anlamına gelir, null ise "hesaplanmamış/geçersiz" demektir.
        /// </summary>
        public void ClearCost()
        {
            Cost = null;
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

        /// <summary>
        /// Kar miktarı (birim başına)
        /// </summary>
        public decimal? CalculateProfitAmount()
        {
            if (Cost.HasValue)
            {
                return Price - Cost.Value;
            }
            return null;
        }
    }
}
