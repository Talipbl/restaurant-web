using Restaurant.Products.Constants;
using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// Ürün kategorisi (Pizza, İçecek, Tatlı vs.)
    /// </summary>
    public class ProductCategory : FullAuditedAggregateRoot<Guid>, IMultiTenant
    {
        /// <summary>
        /// Kategori adı
        /// </summary>
        public string Name { get; private set; }

        /// <summary>
        /// Kod
        /// </summary>
        public string Code { get; private set; }

        /// <summary>
        /// Açıklama
        /// </summary>
        public string? Description { get; private set; }

        /// <summary>
        /// Üst kategori (hiyerarşi için - opsiyonel)
        /// </summary>
        public Guid? ParentCategoryId { get; private set; }

        /// <summary>
        /// İkon/görsel
        /// </summary>
        public string? IconUrl { get; private set; }

        /// <summary>
        /// Renk kodu (UI için - opsiyonel)
        /// </summary>
        public string? ColorCode { get; private set; }

        /// <summary>
        /// Aktif mi?
        /// </summary>
        public bool IsActive { get; private set; }

        /// <summary>
        /// Sıralama
        /// </summary>
        public int DisplayOrder { get; private set; }

        /// <summary>bkz. REST-181 - bu kategorideki ürünler için varsayılan KDV oranı yüzdesi (ör. 10 = %10). Boşsa ProductSettings.DefaultTaxRatePercentage kullanılır (bkz. ProductManager.GetEffectiveTaxRateAsync).</summary>
        public decimal? TaxRate { get; private set; }

        public Guid? TenantId {  get; private set; }

        private ProductCategory() { }

        public ProductCategory(
            Guid id,
            string name,
            string code,
            Guid? parentCategoryId = null
        ) : base(id)
        {
            SetName(name);
            SetCode(code);
            ParentCategoryId = parentCategoryId;
            IsActive = true;
            DisplayOrder = 0;
        }

        public void SetName(string name)
        {
            Name = Check.NotNullOrWhiteSpace(name, nameof(name), ProductCategoryConsts.MaxNameLength);
        }

        public void SetCode(string code)
        {
            Code = Check.NotNullOrWhiteSpace(code, nameof(code), ProductCategoryConsts.MaxCodeLength);
        }

        public void SetDescription(string? description)
        {
            Description = description;
        }

        public void SetParentCategory(Guid? parentCategoryId)
        {
            // Self-reference kontrolü
            if (parentCategoryId.HasValue && parentCategoryId.Value == Id)
            {
                throw new InvalidOperationException("Category cannot be its own parent");
            }

            ParentCategoryId = parentCategoryId;
        }

        public void SetIconUrl(string? iconUrl)
        {
            IconUrl = iconUrl;
        }

        public void SetColorCode(string? colorCode)
        {
            ColorCode = colorCode;
        }

        public void SetDisplayOrder(int order)
        {
            DisplayOrder = order;
        }

        /// <summary>bkz. REST-181 - null geçilirse override kaldırılır, ayar/varsayılan zincirine geri döner.</summary>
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
    }
}
