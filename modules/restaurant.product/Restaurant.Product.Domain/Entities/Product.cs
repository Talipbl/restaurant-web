using Restaurant.Products.Constants;
using System;
using System.Collections.Generic;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// bkz. REST-203 - şemsiye katalog kaydı (menü öğesi ailesi). Fiyat/birim/stok modu gibi
    /// satılabilir-birim alanları artık burada DEĞİL, <see cref="ProductVariant"/>'ta (bkz.
    /// Variants navigation) - her Product'ın EN AZ BİR ProductVariant'ı olmak ZORUNDADIR
    /// (değişmez, bkz. ProductManager). Tek varyantlı ürünlerde (IsDefault=true, Name=null)
    /// "varyant" kullanıcı için görünmez bir kavram olarak kalır. Tenant geneli katalog kaydı -
    /// hangi şubelerde satışa açık olduğu artık ProductVariant bazında
    /// <see cref="ProductOrganizationUnit"/> ara tablosuyla yönetilir.
    /// </summary>
    public class Product : FullAuditedAggregateRoot<Guid>, IMultiTenant
    {
        /// <summary>
        /// Ürün adı
        /// </summary>
        public string Name { get; private set; }

        /// <summary>
        /// Ürün kodu - artık aile SKU'su (bkz. REST-203); tenant sınırları içinde hâlâ benzersiz.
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

        /// <summary>bkz. REST-181 - kategori varsayılanını geçersiz kılan ürün bazlı KDV oranı yüzdesi. Boşsa ProductCategory.TaxRate, o da boşsa ProductSettings.DefaultTaxRatePercentage kullanılır (bkz. ProductManager.GetEffectiveTaxRateAsync). Varyant değil ürün seviyesinde - boy değişince KDV dilimi değişmez.</summary>
        public decimal? TaxRate { get; private set; }

        public Guid? TenantId { get; set; }

        /// <summary>
        /// bkz. REST-203 - bu ürünün satılabilir birimleri. EF konfigürasyonu için bkz.
        /// ProductDbContextModelCreatingExtensions - bu ilişki YALNIZCA orada, tek bir yerde
        /// tanımlanmalı; aynı ProductId FK'sı için ikinci bir HasOne/HasMany çağrısı EF Core'un
        /// ayrı bir "shadow" ilişki (ör. ProductId1 kolonu) üretmesine yol açar (bkz.
        /// ProductOrganizationUnit'teki aynı desen/uyarı).
        /// </summary>
        public virtual List<ProductVariant> Variants { get; private set; } = new();

        protected Product() { }

        public Product(
            Guid id,
            string name,
            string code,
            Guid categoryId
        ) : base(id)
        {
            SetName(name);
            SetCode(code);
            SetCategory(categoryId);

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

        public void SetImageUrl(string? imageUrl)
        {
            ImageUrl = imageUrl;
        }

        public void SetDisplayOrder(int order)
        {
            DisplayOrder = order;
        }

        /// <summary>bkz. REST-181 - null geçilirse override kaldırılır, kategori/ayar zincirine geri döner.</summary>
        public void SetTaxRate(decimal? taxRate)
        {
            if (taxRate.HasValue && (taxRate.Value < 0 || taxRate.Value > 100))
            {
                throw new ArgumentException("TaxRate must be between 0 and 100");
            }

            TaxRate = taxRate;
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
