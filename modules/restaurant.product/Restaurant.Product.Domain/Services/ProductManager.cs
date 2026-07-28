using Microsoft.Extensions.DependencyInjection;
using Restaurant.Products.Entities;
using Restaurant.Products.Settings;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.Guids;
using Volo.Abp.Settings;

namespace Restaurant.Products.Services
{
    public class ProductManager : DomainService, ITransientDependency
    {
        private readonly IRepository<Product, Guid> _productRepository;
        private readonly IRepository<ProductCategory, Guid> _categoryRepository;
        private readonly IRepository<ProductOrganizationUnit, Guid> _productOrganizationUnitRepository;
        private readonly IDataFilter _dataFilter;
        private readonly ISettingProvider _settingProvider;

        public ProductManager(
            IRepository<Product, Guid> productRepository,
            IRepository<ProductCategory, Guid> categoryRepository,
            IRepository<ProductOrganizationUnit, Guid> productOrganizationUnitRepository,
            IDataFilter dataFilter,
            ISettingProvider settingProvider)
        {
            _productRepository = productRepository;
            _categoryRepository = categoryRepository;
            _productOrganizationUnitRepository = productOrganizationUnitRepository;
            _dataFilter = dataFilter;
            _settingProvider = settingProvider;
        }

        /// <summary>
        /// Ürün oluştur (kategori kontrolü ile)
        /// </summary>
        public async Task<Product> CreateProductAsync(
            string name,
            string code,
            Guid categoryId,
            decimal price,
            string unit,
            string currency)
        {
            // Kategori mevcut mu kontrol
            var categoryExists = await _categoryRepository.AnyAsync(c => c.Id == categoryId && c.IsActive);
            if (!categoryExists)
                throw new BusinessException(ProductErrorCodes.CategoryNotFound)
                    .WithData("CategoryId", categoryId);

            // Code unique mi kontrol
            var codeExists = await _productRepository.AnyAsync(p => p.Code == code);
            if (codeExists)
                throw new BusinessException(ProductErrorCodes.DuplicateCode)
                    .WithData("Code", code);

            var product = new Product(
                GuidGenerator.Create(),
                name,
                code,
                categoryId,
                price,
                unit,
                currency
            );

            return product;
        }

        /// <summary>
        /// Ürünü belirtilen şubede satışa açar. Zaten açıksa no-op. Satır zaten (yalnızca maliyet
        /// için) var olsa bile o satır korunur, sadece IsAvailableForSale set edilir.
        /// </summary>
        public async Task EnableForOrganizationUnitAsync(Guid productId, Guid organizationUnitId)
        {
            var link = await GetOrCreateProductOrganizationUnitAsync(productId, organizationUnitId);
            link.Enable();
            await _productOrganizationUnitRepository.UpdateAsync(link);
        }

        /// <summary>
        /// Ürünü belirtilen şubede satıştan kaldırır. Satır (maliyet geçmişi için) silinmez,
        /// yalnızca IsAvailableForSale kapatılır. Hiç kayıt yoksa no-op.
        /// </summary>
        public async Task DisableForOrganizationUnitAsync(Guid productId, Guid organizationUnitId)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var link = await _productOrganizationUnitRepository.FirstOrDefaultAsync(
                    x => x.ProductId == productId && x.OrganizationUnitId == organizationUnitId);

                if (link == null)
                {
                    return;
                }

                link.Disable();
                await _productOrganizationUnitRepository.UpdateAsync(link);
            }
        }

        /// <summary>
        /// Belirtilen şubedeki ürün maliyetini günceller (reçete maliyet hesaplamasından,
        /// Ingredient.UnitCost üzerinden - bkz. RecipeAppService). Satır yoksa oluşturulur
        /// (satışa açık olmadan - yalnızca maliyet kaydı için).
        /// </summary>
        public async Task UpdateProductCostForOrganizationUnitAsync(
            Guid productId,
            Guid organizationUnitId,
            decimal cost,
            string currency)
        {
            var link = await GetOrCreateProductOrganizationUnitAsync(productId, organizationUnitId);
            link.UpdateCost(cost, currency);
            await _productOrganizationUnitRepository.UpdateAsync(link);
        }

        /// <summary>
        /// Belirtilen şubedeki ürün maliyetini bilinmez duruma getirir (ör. o şubede bu ürünü
        /// hesaplayan son reçete silindiğinde). Hiç kayıt yoksa no-op.
        /// </summary>
        public async Task ClearProductCostForOrganizationUnitAsync(Guid productId, Guid organizationUnitId)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var link = await _productOrganizationUnitRepository.FirstOrDefaultAsync(
                    x => x.ProductId == productId && x.OrganizationUnitId == organizationUnitId);

                if (link == null)
                {
                    return;
                }

                link.ClearCost();
                await _productOrganizationUnitRepository.UpdateAsync(link);
            }
        }

        private async Task<ProductOrganizationUnit> GetOrCreateProductOrganizationUnitAsync(Guid productId, Guid organizationUnitId)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var existing = await _productOrganizationUnitRepository.FirstOrDefaultAsync(
                    x => x.ProductId == productId && x.OrganizationUnitId == organizationUnitId);

                if (existing != null)
                {
                    return existing;
                }

                var link = new ProductOrganizationUnit(GuidGenerator.Create(), productId, organizationUnitId);
                await _productOrganizationUnitRepository.InsertAsync(link);
                return link;
            }
        }

        /// <summary>
        /// Fiyat makul mu kontrol et (kar marjı kontrolü). Maliyet artık şubeye özel olduğundan
        /// (bkz. ProductOrganizationUnit), çağıran taraf hangi şubenin maliyetiyle
        /// karşılaştırılacağını açıkça belirtmeli.
        /// </summary>
        public bool IsPriceReasonable(decimal? cost, decimal price, decimal minimumMarginPercentage)
        {
            if (!cost.HasValue || cost.Value <= 0)
                return true; // Maliyet henüz hesaplanmamışsa validate etme

            var profitMargin = ((price - cost.Value) / cost.Value) * 100;

            return profitMargin >= minimumMarginPercentage;
        }

        /// <summary>
        /// Zaten yüklenmiş bir ürün üzerinde fiyatı ayarlar. organizationUnitId verilirse o
        /// şubenin güncel maliyetine göre kar marjı doğrulanır; verilmezse (veya o şubede henüz
        /// maliyet hesaplanmamışsa) doğrulama atlanır.
        /// </summary>
        public async Task SetProductPriceAsync(
            Product product,
            decimal newPrice,
            Guid? organizationUnitId = null,
            bool validateMargin = true,
            decimal? minimumMarginPercentage = null)
        {
            decimal? cost = null;
            if (validateMargin && organizationUnitId.HasValue)
            {
                using (_dataFilter.Disable<IMultiOrganizationUnit>())
                {
                    var link = await _productOrganizationUnitRepository.FirstOrDefaultAsync(
                        x => x.ProductId == product.Id && x.OrganizationUnitId == organizationUnitId.Value);
                    cost = link?.Cost;
                }
            }

            product.SetPrice(newPrice);

            if (validateMargin)
            {
                var effectiveMinimumMargin = minimumMarginPercentage
                    ?? await _settingProvider.GetAsync<decimal>(ProductSettings.MinimumProfitMarginPercentage);

                if (!IsPriceReasonable(cost, newPrice, effectiveMinimumMargin))
                {
                    var profitMargin = cost.HasValue && cost.Value > 0 ? ((newPrice - cost.Value) / cost.Value) * 100 : (decimal?)null;

                    throw new BusinessException(ProductErrorCodes.InsufficientProfitMargin)
                        .WithData("Price", newPrice)
                        .WithData("ProfitMargin", profitMargin?.ToString("F2"))
                        .WithData("MinimumMargin", effectiveMinimumMargin);
                }
            }
        }
    }
}
