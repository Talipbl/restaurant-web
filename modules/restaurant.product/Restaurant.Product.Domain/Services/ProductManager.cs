using Microsoft.Extensions.DependencyInjection;
using Restaurant.Products.Entities;
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.Guids;

namespace Restaurant.Products.Services
{
    /// <summary>
    /// Ürün yönetimi domain service
    /// </summary>
    public class ProductManager : DomainService, ITransientDependency
    {
        private readonly IRepository<Product, Guid> _productRepository;
        private readonly IRepository<ProductCategory, Guid> _categoryRepository;

        public ProductManager(
            IRepository<Product, Guid> productRepository,
            IRepository<ProductCategory, Guid> categoryRepository)
        {
            _productRepository = productRepository;
            _categoryRepository = categoryRepository;
        }

        /// <summary>
        /// Ürün oluştur (kategori kontrolü ile)
        /// </summary>
        public async Task<Product> CreateProductAsync(
            string name,
            string code,
            Guid organizationUnitId,
            Guid categoryId,
            decimal price,
            string unit = "pcs",
            string currency = "TRY")
        {
            // Kategori mevcut mu kontrol
            var categoryExists = await _categoryRepository.AnyAsync(c => c.Id == categoryId && c.IsActive);
            if (!categoryExists)
            {
                throw new BusinessException(
                    code: "Product:CategoryNotFound",
                    message: $"Active category with ID {categoryId} not found"
                );
            }

            // Code unique mi kontrol
            var codeExists = await _productRepository.AnyAsync(p => p.Code == code);
            if (codeExists)
            {
                throw new BusinessException(
                    code: "Product:DuplicateCode",
                    message: $"Product with code '{code}' already exists"
                );
            }

            var product = new Product(
                GuidGenerator.Create(),
                name,
                code,
                organizationUnitId,
                categoryId,
                price,
                unit,
                currency
            );

            return product;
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
                throw new BusinessException(
                    code: "Product:InsufficientProfitMargin",
                    message: $"Price {newPrice} results in profit margin of {product.ProfitMarginPercentage:F2}%, " +
                             $"which is below minimum {minimumMarginPercentage}%"
                );
            }
        }
    }
}
