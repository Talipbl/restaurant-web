using Restaurant.Products.Constants;
using System;
using System.Collections.Generic;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// Ürün ailesini ve temel katalog tanımını temsil eder. Fiyat, stok ve satılabilirlik bilgileri ürün varyantları üzerinden yönetilir.
    /// </summary>
    public class Product : FullAuditedAggregateRoot<Guid>, IMultiTenant
    {
        /// <summary>
        /// Ürün adı
        /// </summary>
        public string Name { get; private set; }

        /// <summary>
        /// Ürün kodu (SKU). Tenant sınırları içinde benzersizdir.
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

        /// <summary>Kategori varsayılanını geçersiz kılan ürün bazlı KDV oranı yüzdesi. Boş bırakılırsa kategori veya genel sistem varsayılanı kullanılır.</summary>
        public decimal? TaxRate { get; private set; }

        public Guid? TenantId { get; set; }

        /// <summary>
        /// Bu ürüne ait satılabilir varyantların listesi.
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

        /// <summary>Ürün bazlı KDV oranını belirler. Boş geçilirse kategori veya genel varsayılan değere dönülür.</summary>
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
