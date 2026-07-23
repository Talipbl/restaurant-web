using Microsoft.Extensions.DependencyInjection;
using Restaurant.Products.Entities;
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

namespace Restaurant.Products.Services
{
    public class ProductManager : DomainService, ITransientDependency
    {
        private readonly IRepository<Product, Guid> _productRepository;
        private readonly IRepository<ProductCategory, Guid> _categoryRepository;
        private readonly IRepository<ProductOrganizationUnit, Guid> _productOrganizationUnitRepository;
        private readonly IDataFilter _dataFilter;

        public ProductManager(
            IRepository<Product, Guid> productRepository,
            IRepository<ProductCategory, Guid> categoryRepository,
            IRepository<ProductOrganizationUnit, Guid> productOrganizationUnitRepository,
            IDataFilter dataFilter)
        {
            _productRepository = productRepository;
            _categoryRepository = categoryRepository;
            _productOrganizationUnitRepository = productOrganizationUnitRepository;
            _dataFilter = dataFilter;
        }

        /// <summary>
        /// Ürün oluştur (kategori kontrolü ile)
        /// </summary>
        public async Task<Product> CreateProductAsync(
            string name,
            string code,
            Guid categoryId,
            decimal price,
            string unit = "pcs",
            string currency = "TRY")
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
        /// Ürünü belirtilen şubede satışa açar. Zaten açıksa no-op.
        /// </summary>
        public async Task EnableForOrganizationUnitAsync(Guid productId, Guid organizationUnitId)
        {
            using (_dataFilter.Disable<ISoftDelete>())
            {
                var existingLink = await _productOrganizationUnitRepository.GetAsync(
                    x => x.ProductId == productId && x.OrganizationUnitId == organizationUnitId);

                if (existingLink != null)
                {
                    existingLink.IsDeleted = false;
                    await _productOrganizationUnitRepository.UpdateAsync(existingLink);
                    return;
                }

                await _productOrganizationUnitRepository.InsertAsync(
                    new ProductOrganizationUnit(GuidGenerator.Create(), productId, organizationUnitId));
            }
        }

        /// <summary>
        /// Ürünü belirtilen şubede satıştan kaldırır. Zaten kapalıysa no-op.
        /// </summary>
        public async Task DisableForOrganizationUnitAsync(Guid productId, Guid organizationUnitId)
        {
            var link = await _productOrganizationUnitRepository.FirstOrDefaultAsync(
                x => x.ProductId == productId && x.OrganizationUnitId == organizationUnitId);

            if (link == null)
            {
                return;
            }

            await _productOrganizationUnitRepository.DeleteAsync(link);
        }

        /// <summary>
        /// Ürün maliyetini güncelle (reçete maliyetinden)
        /// </summary>
        public async Task UpdateProductCostAsync(Guid productId, decimal cost)
        {
            var product = await _productRepository.GetAsync(productId);
            product.UpdateCost(cost);
        }

        /// <summary>
        /// Ürün maliyetini bilinmez duruma getir (ör. ürüne bağlı son reçete silindiğinde).
        /// </summary>
        public async Task ClearProductCostAsync(Guid productId)
        {
            var product = await _productRepository.GetAsync(productId);
            product.ClearCost();
        }

        /// <summary>
        /// Fiyat makul mu kontrol et (kar marjı kontrolü)
        /// </summary>
        public bool IsPriceReasonable(Product product, decimal minimumMarginPercentage = 20)
        {
            if (!product.Cost.HasValue)
                return true; // Maliyet henüz hesaplanmamışsa validate etme

            var profitMargin = product.ProfitMarginPercentage ?? 0;

            return profitMargin >= minimumMarginPercentage;
        }

        /// <summary>
        /// Ürün fiyatını güncelle (kar marjı kontrolü ile)
        /// </summary>
        public async Task UpdateProductPriceAsync(
            Guid productId,
            decimal newPrice,
            bool validateMargin = true,
            decimal minimumMarginPercentage = 20)
        {
            var product = await _productRepository.GetAsync(productId);

            SetProductPrice(product, newPrice, validateMargin, minimumMarginPercentage);
        }

        /// <summary>
        /// Zaten yüklenmiş bir ürün üzerinde fiyatı ayarlar ve kar marjını doğrular.
        /// AppService katmanının SetPrice'ı doğrudan çağırıp bu doğrulamayı bypass etmesini önlemek için kullanılır.
        /// </summary>
        public void SetProductPrice(
            Product product,
            decimal newPrice,
            bool validateMargin = true,
            decimal minimumMarginPercentage = 20)
        {
            product.SetPrice(newPrice);

            if (validateMargin && !IsPriceReasonable(product, minimumMarginPercentage))
            {
                throw new BusinessException(ProductErrorCodes.InsufficientProfitMargin)
                    .WithData("Price", newPrice)
                    .WithData("ProfitMargin", product.ProfitMarginPercentage?.ToString("F2"))
                    .WithData("MinimumMargin", minimumMarginPercentage);
            }
        }
    }
}
