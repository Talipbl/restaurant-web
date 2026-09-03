using Microsoft.AspNetCore.Authorization;
using Restaurant.Products.Dtos;
using Restaurant.Products.Entities;
using Restaurant.Products.Permissions;
using Restaurant.Products.Repositories;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Products.Services
{
    /// <summary>
    /// bkz. REST-282 - varyant barkodlarının yönetimi ve satış akışının barkod araması. Kurallar
    /// (benzersizlik, tür/kontrol hanesi doğrulaması, tek asıl barkod) ProductManager ve
    /// ProductBarcode entity'sindedir; bu servis ince kalır.
    /// </summary>
    public class ProductBarcodesAppService : AppService, IProductBarcodesAppService
    {
        private readonly IProductBarcodeRepository _productBarcodeRepository;
        private readonly IRepository<Product, Guid> _productRepository;
        private readonly ProductManager _productManager;

        public ProductBarcodesAppService(
            IProductBarcodeRepository productBarcodeRepository,
            IRepository<Product, Guid> productRepository,
            ProductManager productManager)
        {
            _productBarcodeRepository = productBarcodeRepository;
            _productRepository = productRepository;
            _productManager = productManager;
        }

        public async Task<List<ProductBarcodeDto>> GetListAsync(Guid productVariantId)
        {
            var barcodes = await _productBarcodeRepository.GetListByProductVariantIdAsync(productVariantId);

            return barcodes
                .Select(b => ObjectMapper.Map<ProductBarcode, ProductBarcodeDto>(b))
                .ToList();
        }

        [Authorize(Policy = ProductPermissions.Products.Create)]
        public async Task<ProductBarcodeDto> CreateAsync(Guid productVariantId, CreateOrUpdateProductBarcodeDto input)
        {
            var barcode = await _productManager.AddBarcodeAsync(
                productVariantId,
                input.Value,
                input.Type,
                input.UnitMultiplier,
                input.IsPrimary
            );

            return ObjectMapper.Map<ProductBarcode, ProductBarcodeDto>(barcode);
        }

        [Authorize(Policy = ProductPermissions.Products.Update)]
        public async Task<ProductBarcodeDto> UpdateAsync(Guid id, CreateOrUpdateProductBarcodeDto input)
        {
            var barcode = await _productManager.UpdateBarcodeAsync(
                id,
                input.Value,
                input.Type,
                input.UnitMultiplier,
                input.IsPrimary
            );

            return ObjectMapper.Map<ProductBarcode, ProductBarcodeDto>(barcode);
        }

        [Authorize(Policy = ProductPermissions.Products.Delete)]
        public async Task DeleteAsync(Guid id)
        {
            await _productManager.DeleteBarcodeAsync(id);
        }

        [Authorize(Policy = ProductPermissions.Products.Update)]
        public async Task<ProductBarcodeDto> ActivateAsync(Guid id)
        {
            var barcode = await _productManager.SetBarcodeActiveAsync(id, isActive: true);
            return ObjectMapper.Map<ProductBarcode, ProductBarcodeDto>(barcode);
        }

        [Authorize(Policy = ProductPermissions.Products.Update)]
        public async Task<ProductBarcodeDto> DeactivateAsync(Guid id)
        {
            var barcode = await _productManager.SetBarcodeActiveAsync(id, isActive: false);
            return ObjectMapper.Map<ProductBarcode, ProductBarcodeDto>(barcode);
        }

        public async Task<BarcodeLookupResultDto?> LookupAsync(string value)
        {
            var resolution = await _productManager.ResolveVariantByBarcodeAsync(value);
            if (resolution == null)
            {
                return null;
            }

            var (variant, unitMultiplier, matchedByBarcode) = resolution.Value;
            var product = await _productRepository.FindAsync(variant.ProductId);

            return new BarcodeLookupResultDto
            {
                ProductVariantId = variant.Id,
                ProductId = variant.ProductId,
                Name = BuildVariantDisplayName(product?.Name, variant.Name),
                Code = variant.Code,
                Price = variant.Price,
                Unit = variant.Unit,
                StockMode = variant.StockMode,
                Quantity = unitMultiplier,
                MatchedByBarcode = matchedByBarcode
            };
        }

        /// <summary>bkz. ProductVariantsAppService.BuildVariantDisplayName - AYNI gösterim sözleşmesi.</summary>
        private static string BuildVariantDisplayName(string? productName, string? variantName)
        {
            return variantName != null ? $"{productName} - {variantName}" : productName ?? string.Empty;
        }
    }
}
