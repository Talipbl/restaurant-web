using Microsoft.Extensions.DependencyInjection;
using Restaurant.Inventory;
using Restaurant.Products.Entities;
using Restaurant.Products.Enums;
using Restaurant.Products.Repositories;
using Restaurant.Products.Settings;
using Restaurant.Shared.Enums;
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
        private readonly IRepository<ProductVariant, Guid> _productVariantRepository;
        private readonly IRepository<ProductOrganizationUnit, Guid> _productOrganizationUnitRepository;
        private readonly IRepository<ProductCostSnapshot, Guid> _productCostSnapshotRepository;
        private readonly IProductVariantPriceRepository _productVariantPriceRepository;
        private readonly IProductBarcodeRepository _productBarcodeRepository;
        private readonly IDataFilter _dataFilter;
        private readonly ISettingProvider _settingProvider;

        public ProductManager(
            IRepository<Product, Guid> productRepository,
            IRepository<ProductCategory, Guid> categoryRepository,
            IRepository<ProductVariant, Guid> productVariantRepository,
            IRepository<ProductOrganizationUnit, Guid> productOrganizationUnitRepository,
            IRepository<ProductCostSnapshot, Guid> productCostSnapshotRepository,
            IProductVariantPriceRepository productVariantPriceRepository,
            IProductBarcodeRepository productBarcodeRepository,
            IDataFilter dataFilter,
            ISettingProvider settingProvider)
        {
            _productRepository = productRepository;
            _categoryRepository = categoryRepository;
            _productVariantRepository = productVariantRepository;
            _productOrganizationUnitRepository = productOrganizationUnitRepository;
            _productCostSnapshotRepository = productCostSnapshotRepository;
            _productVariantPriceRepository = productVariantPriceRepository;
            _productBarcodeRepository = productBarcodeRepository;
            _dataFilter = dataFilter;
            _settingProvider = settingProvider;
        }

        /// <summary>
        /// Ürün kaydını ve zorunlu varsayılan varyantını tek işlemde oluşturur. Varsayılan varyant kodu aksi belirtilmedikçe ürün koduyla aynı atanır.
        /// </summary>
        public async Task<(Product Product, ProductVariant DefaultVariant)> CreateProductAsync(
            string name,
            string code,
            Guid categoryId,
            decimal price,
            string unit,
            string currency,
            string? variantCode = null)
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

            var effectiveVariantCode = string.IsNullOrWhiteSpace(variantCode) ? code : variantCode;

            await EnsureVariantCodeIsUniqueAsync(effectiveVariantCode);

            var product = new Product(
                GuidGenerator.Create(),
                name,
                code,
                categoryId
            );
            await _productRepository.InsertAsync(product);

            var defaultVariant = new ProductVariant(
                GuidGenerator.Create(),
                product.Id,
                name: null,
                effectiveVariantCode,
                price,
                unit,
                currency,
                isDefault: true
            );
            await _productVariantRepository.InsertAsync(defaultVariant);

            return (product, defaultVariant);
        }

        /// <summary>
        /// Var olan bir ürüne ek bir varyant tanımlar. Kodun benzersizliği kontrol edilir ve yeni varyant kaydedilir.
        /// </summary>
        public async Task<ProductVariant> CreateVariantAsync(
            Guid productId,
            string? name,
            string code,
            decimal price,
            string unit,
            string? currency = null)
        {
            var product = await _productRepository.GetAsync(productId);

            await EnsureVariantCodeIsUniqueAsync(code);

            var variant = new ProductVariant(
                GuidGenerator.Create(),
                product.Id,
                name,
                code,
                price,
                unit,
                currency ?? await _settingProvider.GetOrNullAsync(ProductSettings.DefaultCurrency) ?? "TRY",
                isDefault: false
            );
            await _productVariantRepository.InsertAsync(variant);

            return variant;
        }

        private async Task EnsureVariantCodeIsUniqueAsync(string code)
        {
            var variantCodeExists = await _productVariantRepository.AnyAsync(v => v.Code == code);
            if (variantCodeExists)
                throw new BusinessException(ProductErrorCodes.DuplicateVariantCode)
                    .WithData("Code", code);
        }

        /// <summary>Ürünün varsayılan varyantını getirir. Varsayılan varyant bulunamazsa hata fırlatır.</summary>
        public async Task<ProductVariant> GetDefaultVariantAsync(Guid productId)
        {
            var variant = await _productVariantRepository.FirstOrDefaultAsync(v => v.ProductId == productId && v.IsDefault);
            if (variant == null)
            {
                throw new BusinessException(ProductErrorCodes.VariantNotFound)
                    .WithData("ProductId", productId);
            }

            return variant;
        }

        /// <summary>Belirtilen varyantı siler. Ürünün kalan tek varyantının silinmesine izin verilmez.</summary>
        public async Task DeleteVariantAsync(Guid productVariantId)
        {
            var variant = await _productVariantRepository.GetAsync(productVariantId);
            await EnsureVariantIsNotLastAsync(variant.ProductId, productVariantId);

            await _productVariantRepository.DeleteAsync(variant);
        }

        public async Task EnsureVariantIsNotLastAsync(Guid productId, Guid productVariantId)
        {
            var variantCount = await _productVariantRepository.CountAsync(v => v.ProductId == productId);
            if (variantCount <= 1)
            {
                throw new BusinessException(ProductErrorCodes.CannotDeleteLastVariant)
                    .WithData("ProductId", productId)
                    .WithData("ProductVariantId", productVariantId);
            }
        }

        /// <summary>
        /// Varyantı belirtilen şubede satışa açar. Mevcut şube kaydı varsa korunarak satış durumu aktif edilir.
        /// </summary>
        public async Task EnableForOrganizationUnitAsync(Guid productVariantId, Guid organizationUnitId)
        {
            var link = await GetOrCreateProductOrganizationUnitAsync(productVariantId, organizationUnitId);
            link.Enable();
            await _productOrganizationUnitRepository.UpdateAsync(link);
        }

        /// <summary>
        /// Varyantı belirtilen şubede satıştan kaldırır. Maliyet kaydı korunarak yalnızca satış durumu pasife alınır.
        /// </summary>
        public async Task DisableForOrganizationUnitAsync(Guid productVariantId, Guid organizationUnitId)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var link = await _productOrganizationUnitRepository.FirstOrDefaultAsync(
                    x => x.ProductVariantId == productVariantId && x.OrganizationUnitId == organizationUnitId);

                if (link == null)
                {
                    return;
                }

                link.Disable();
                await _productOrganizationUnitRepository.UpdateAsync(link);
            }
        }

        /// <summary>
        /// Belirtilen şubedeki varyant maliyetini ve kaynak reçete bilgilerini günceller. Maliyet değiştiğinde geçmiş takibi için anlık görüntü kaydı oluşturulur.
        /// </summary>
        public async Task UpdateProductCostForOrganizationUnitAsync(
            Guid productVariantId,
            Guid organizationUnitId,
            decimal cost,
            string currency,
            Guid sourceRecipeId,
            int sourceRecipeVersionNumber)
        {
            var link = await GetOrCreateProductOrganizationUnitAsync(productVariantId, organizationUnitId);

            // Yalnızca gerçek bir maliyet değişikliği olduğunda snapshot kaydı oluşturulur.
            var costChanged = link.Cost != cost;

            link.UpdateCost(cost, currency, sourceRecipeId, sourceRecipeVersionNumber);
            await _productOrganizationUnitRepository.UpdateAsync(link);

            if (costChanged)
            {
                await _productCostSnapshotRepository.InsertAsync(
                    new ProductCostSnapshot(
                        GuidGenerator.Create(),
                        productVariantId,
                        cost,
                        currency,
                        organizationUnitId,
                        sourceRecipeId,
                        sourceRecipeVersionNumber));
            }
        }

        /// <summary>
        /// Belirtilen şubedeki varyant maliyetini ve kaynak reçete bilgilerini sıfırlar.
        /// </summary>
        public async Task ClearProductCostForOrganizationUnitAsync(Guid productVariantId, Guid organizationUnitId)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var link = await _productOrganizationUnitRepository.FirstOrDefaultAsync(
                    x => x.ProductVariantId == productVariantId && x.OrganizationUnitId == organizationUnitId);

                if (link == null)
                {
                    return;
                }

                link.ClearCost();
                await _productOrganizationUnitRepository.UpdateAsync(link);
            }
        }

        /// <summary>
        /// Silinen bir reçeteyi kaynak gösteren tüm şube maliyet kayıtlarını temizler.
        /// </summary>
        public async Task ClearProductCostBySourceRecipeIdAsync(Guid recipeId)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var links = await _productOrganizationUnitRepository.GetListAsync(
                    x => x.SourceRecipeId == recipeId);

                foreach (var link in links)
                {
                    link.ClearCost();
                    await _productOrganizationUnitRepository.UpdateAsync(link);
                }
            }
        }

        /// <summary>
        /// Şube bazında varyanta elle girilen alerjen bilgilerini ve çapraz bulaşma notunu kaydeder.
        /// </summary>
        public async Task SetManualAllergenInfoAsync(Guid productVariantId, Guid organizationUnitId, AllergenType allergenTags, string? crossContaminationNote)
        {
            var link = await GetOrCreateProductOrganizationUnitAsync(productVariantId, organizationUnitId);
            link.SetManualAllergenInfo(allergenTags, crossContaminationNote);
            await _productOrganizationUnitRepository.UpdateAsync(link);
        }

        private async Task<ProductOrganizationUnit> GetOrCreateProductOrganizationUnitAsync(Guid productVariantId, Guid organizationUnitId)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var existing = await _productOrganizationUnitRepository.FirstOrDefaultAsync(
                    x => x.ProductVariantId == productVariantId && x.OrganizationUnitId == organizationUnitId);

                if (existing != null)
                {
                    return existing;
                }

                var link = new ProductOrganizationUnit(GuidGenerator.Create(), productVariantId, organizationUnitId);
                await _productOrganizationUnitRepository.InsertAsync(link);
                return link;
            }
        }

        /// <summary>
        /// Verilen fiyat ve maliyet üzerinden asgari kâr marjının sağlanıp sağlanmadığını kontrol eder.
        /// </summary>
        public bool IsPriceReasonable(decimal? cost, decimal price, decimal minimumMarginPercentage)
        {
            if (!cost.HasValue || cost.Value <= 0)
                return true; // Maliyet henüz hesaplanmamışsa validate etme

            var profitMargin = ((price - cost.Value) / cost.Value) * 100;

            return profitMargin >= minimumMarginPercentage;
        }

        /// <summary>
        /// Ürün için geçerli KDV oranını hiyerarşik olarak belirler. Sırasıyla ürün, kategori ve sistem varsayılan KDV oranı kontrol edilir.
        /// </summary>
        public async Task<decimal> GetEffectiveTaxRateAsync(Product product)
        {
            if (product.TaxRate.HasValue)
            {
                return product.TaxRate.Value;
            }

            var category = await _categoryRepository.FindAsync(product.CategoryId);
            if (category?.TaxRate.HasValue == true)
            {
                return category.TaxRate!.Value;
            }

            return await _settingProvider.GetAsync<decimal>(ProductSettings.DefaultTaxRatePercentage);
        }

        /// <summary>
        /// Varyantın varsayılan satış fiyatını günceller. Şube belirtilmişse kâr marjı brüt fiyat ve KDV oranı üzerinden doğrulanır.
        /// </summary>
        public async Task SetProductPriceAsync(
            ProductVariant productVariant,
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
                        x => x.ProductVariantId == productVariant.Id && x.OrganizationUnitId == organizationUnitId.Value);
                    cost = link?.Cost;
                }
            }

            productVariant.SetPrice(newPrice);

            if (validateMargin)
            {
                var product = await _productRepository.GetAsync(productVariant.ProductId);
                await ValidateMarginAsync(cost, newPrice, product, minimumMarginPercentage);
            }
        }

        /// <summary>
        /// Brüt satış fiyatının net tutarı üzerinden asgari kâr marjını doğrular. Yetersiz kâr marjı tespit edilirse hata fırlatır.
        /// </summary>
        private async Task ValidateMarginAsync(decimal? cost, decimal grossPrice, Product product, decimal? minimumMarginPercentage)
        {
            var effectiveMinimumMargin = minimumMarginPercentage
                ?? await _settingProvider.GetAsync<decimal>(ProductSettings.MinimumProfitMarginPercentage);

            var taxRate = await GetEffectiveTaxRateAsync(product);
            var netPrice = grossPrice / (1 + taxRate / 100m);

            if (!IsPriceReasonable(cost, netPrice, effectiveMinimumMargin))
            {
                var profitMargin = cost.HasValue && cost.Value > 0 ? ((netPrice - cost.Value) / cost.Value) * 100 : (decimal?)null;

                throw new BusinessException(ProductErrorCodes.InsufficientProfitMargin)
                    .WithData("Price", grossPrice)
                    .WithData("ProfitMargin", profitMargin?.ToString("F2"))
                    .WithData("MinimumMargin", effectiveMinimumMargin);
            }
        }

        /// <summary>
        /// Belirtilen şube ve satış kanalına göre geçerli satış fiyatını belirler. Şube veya kanala özel fiyat yoksa varyantın varsayılan fiyatı döner.
        /// </summary>
        public async Task<decimal> GetEffectivePriceAsync(ProductVariant variant, Guid organizationUnitId, SalesChannel? salesChannel)
        {
            var overridePrice = await _productVariantPriceRepository.FindEffectiveAsync(variant.Id, organizationUnitId, salesChannel);
            return overridePrice?.Price ?? variant.Price;
        }

        /// <summary>
        /// Belirtilen şube ve satış kanalı için fiyat kuralı tanımlar veya günceller. İsteğe bağlı olarak şube maliyeti üzerinden kâr marjı kontrolü yapılır.
        /// </summary>
        public async Task<ProductVariantPrice> SetVariantPriceForChannelAsync(
            Guid productVariantId,
            Guid organizationUnitId,
            SalesChannel? salesChannel,
            decimal price,
            bool validateMargin = true,
            decimal? minimumMarginPercentage = null)
        {
            var variant = await _productVariantRepository.GetAsync(productVariantId);
            var product = await _productRepository.GetAsync(variant.ProductId);

            if (validateMargin)
            {
                decimal? cost;
                using (_dataFilter.Disable<IMultiOrganizationUnit>())
                {
                    var costLink = await _productOrganizationUnitRepository.FirstOrDefaultAsync(
                        x => x.ProductVariantId == productVariantId && x.OrganizationUnitId == organizationUnitId);
                    cost = costLink?.Cost;
                }

                await ValidateMarginAsync(cost, price, product, minimumMarginPercentage);
            }

            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var existing = await _productVariantPriceRepository.FirstOrDefaultAsync(
                    p => p.ProductVariantId == productVariantId
                        && p.OrganizationUnitId == organizationUnitId
                        && p.SalesChannel == salesChannel);

                if (existing != null)
                {
                    existing.SetPrice(price);
                    await _productVariantPriceRepository.UpdateAsync(existing);
                    return existing;
                }

                var created = new ProductVariantPrice(GuidGenerator.Create(), productVariantId, organizationUnitId, salesChannel, price);
                await _productVariantPriceRepository.InsertAsync(created);
                return created;
            }
        }

        /// <summary>Şube ve satış kanalına özel tanımlanmış fiyat kuralını kaldırır.</summary>
        public async Task DeleteVariantPriceAsync(Guid productVariantPriceId)
        {
            var price = await _productVariantPriceRepository.GetAsync(productVariantPriceId);
            await _productVariantPriceRepository.DeleteAsync(price);
        }

        #region Barcodes

        /// <summary>
        /// Ürün varyantına yeni barkod tanımlar. Barkod türü belirtilmezse otomatik tespit edilir ve benzersizlik kontrolü uygulanır.
        /// </summary>
        public async Task<ProductBarcode> AddBarcodeAsync(
            Guid productVariantId,
            string value,
            BarcodeType? type = null,
            decimal unitMultiplier = 1m,
            bool isPrimary = false)
        {
            await _productVariantRepository.GetAsync(productVariantId);

            var barcode = new ProductBarcode(
                GuidGenerator.Create(),
                productVariantId,
                value,
                type ?? ProductBarcode.DetectType(value),
                unitMultiplier
            );

            await EnsureBarcodeIsUniqueAsync(barcode.NormalizedValue, barcode.Value);

            await _productBarcodeRepository.InsertAsync(barcode);

            if (isPrimary)
            {
                await SetPrimaryBarcodeAsync(barcode);
            }

            return barcode;
        }

        public async Task<ProductBarcode> UpdateBarcodeAsync(
            Guid barcodeId,
            string value,
            BarcodeType? type = null,
            decimal unitMultiplier = 1m,
            bool isPrimary = false)
        {
            var barcode = await _productBarcodeRepository.GetAsync(barcodeId);

            barcode.SetValue(value, type ?? ProductBarcode.DetectType(value));
            barcode.SetUnitMultiplier(unitMultiplier);

            if (barcode.IsActive)
            {
                await EnsureBarcodeIsUniqueAsync(barcode.NormalizedValue, barcode.Value, barcode.Id);
            }

            await _productBarcodeRepository.UpdateAsync(barcode);

            if (isPrimary)
            {
                await SetPrimaryBarcodeAsync(barcode);
            }
            else if (barcode.IsPrimary)
            {
                barcode.ClearPrimary();
                await _productBarcodeRepository.UpdateAsync(barcode);
            }

            return barcode;
        }

        public async Task DeleteBarcodeAsync(Guid barcodeId)
        {
            var barcode = await _productBarcodeRepository.GetAsync(barcodeId);
            await _productBarcodeRepository.DeleteAsync(barcode);
        }

        /// <summary>Barkodun aktiflik durumunu günceller. Pasifleştirilen barkodlar satış aramasında listelenmez.</summary>
        public async Task<ProductBarcode> SetBarcodeActiveAsync(Guid barcodeId, bool isActive)
        {
            var barcode = await _productBarcodeRepository.GetAsync(barcodeId);

            if (isActive)
            {
                await EnsureBarcodeIsUniqueAsync(barcode.NormalizedValue, barcode.Value, barcode.Id);
                barcode.Activate();
            }
            else
            {
                barcode.Deactivate();
                barcode.ClearPrimary();
            }

            await _productBarcodeRepository.UpdateAsync(barcode);
            return barcode;
        }

        /// <summary>Belirtilen barkodu varyantın birincil barkodu olarak belirler ve diğer barkodların birincil işaretini kaldırır.</summary>
        public async Task SetPrimaryBarcodeAsync(ProductBarcode barcode)
        {
            var siblings = await _productBarcodeRepository.GetListByProductVariantIdAsync(barcode.ProductVariantId);

            foreach (var sibling in siblings)
            {
                if (sibling.Id == barcode.Id || !sibling.IsPrimary)
                {
                    continue;
                }

                sibling.ClearPrimary();
                await _productBarcodeRepository.UpdateAsync(sibling);
            }

            barcode.MarkAsPrimary();
            await _productBarcodeRepository.UpdateAsync(barcode);
        }

        /// <summary>
        /// Barkod veya varyant kodu üzerinden satılabilir varyantı çözer. Önce aktif barkodlar, ardından varyant kodu kontrol edilir.
        /// </summary>
        public async Task<(ProductVariant Variant, decimal UnitMultiplier, bool MatchedByBarcode)?> ResolveVariantByBarcodeAsync(string value)
        {
            var normalized = ProductBarcode.Normalize(value);
            if (normalized.Length == 0)
            {
                return null;
            }

            var barcode = await _productBarcodeRepository.FindActiveByNormalizedValueAsync(normalized);
            if (barcode != null)
            {
                var variant = await _productVariantRepository.FindAsync(barcode.ProductVariantId);
                return variant == null ? null : (variant, barcode.UnitMultiplier, true);
            }

            var trimmed = value.Trim();
            var byCode = await _productVariantRepository.FirstOrDefaultAsync(v => v.Code == trimmed);
            return byCode == null ? null : (byCode, 1m, false);
        }

        private async Task EnsureBarcodeIsUniqueAsync(string normalizedValue, string value, Guid? excludedId = null)
        {
            var conflict = await _productBarcodeRepository.FindActiveByNormalizedValueAsync(normalizedValue);
            if (conflict == null || conflict.Id == excludedId)
            {
                return;
            }

            var owner = await _productVariantRepository.FindAsync(conflict.ProductVariantId);

            throw new BusinessException(ProductErrorCodes.DuplicateBarcode)
                .WithData("Value", value)
                .WithData("ProductVariantCode", owner?.Code ?? string.Empty);
        }

        #endregion
    }
}
