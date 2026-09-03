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
        /// bkz. REST-203 - ürün (kategori kontrolü ile) + varsayılan ProductVariant'ı AYNI çağrıda
        /// oluşturur ve insert eder (her Product'ın en az bir varyantı olmak zorunda olduğu
        /// değişmezi başından beri sağlanır). Varsayılan varyantın Code'u, aksi verilmedikçe
        /// Product.Code ile aynıdır - iki alan ayrı unique index kapsamında olduğundan çakışmaz.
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
        /// bkz. REST-182 - var olan bir ürüne EK (varsayılan olmayan) bir varyant ekler. Ürün
        /// bulunamazsa GetAsync'in fırlattığı EntityNotFoundException geçerli olur - CreateProductAsync'in
        /// aksine burada CategoryNotFound gibi ayrı bir kontrol gerekmiyor, ürün zaten var.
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

        /// <summary>bkz. REST-203 - Product'ın (varsa) varsayılan (IsDefault=true) ProductVariant'ı. Her Product'ın tam olarak bir varsayılan varyantı olmalıdır.</summary>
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

        /// <summary>bkz. REST-203 - kabul kriteri: bir Product'ın son varyantı silinemez. Sonraki story'lerdeki varyant CRUD'unun üzerine ekleyeceği zemin.</summary>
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
        /// Varyantı belirtilen şubede satışa açar. Zaten açıksa no-op. Satır zaten (yalnızca maliyet
        /// için) var olsa bile o satır korunur, sadece IsAvailableForSale set edilir.
        /// </summary>
        public async Task EnableForOrganizationUnitAsync(Guid productVariantId, Guid organizationUnitId)
        {
            var link = await GetOrCreateProductOrganizationUnitAsync(productVariantId, organizationUnitId);
            link.Enable();
            await _productOrganizationUnitRepository.UpdateAsync(link);
        }

        /// <summary>
        /// Varyantı belirtilen şubede satıştan kaldırır. Satır (maliyet geçmişi için) silinmez,
        /// yalnızca IsAvailableForSale kapatılır. Hiç kayıt yoksa no-op.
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
        /// Belirtilen şubedeki varyant maliyetini günceller (reçete maliyet hesaplamasından,
        /// Ingredient.UnitCost üzerinden - bkz. RecipeAppService). Satır yoksa oluşturulur
        /// (satışa açık olmadan - yalnızca maliyet kaydı için). bkz. REST-178 - maliyetin hangi
        /// reçete/versiyondan geldiği (sourceRecipeId/sourceRecipeVersionNumber) izlenir.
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

            // bkz. REST-178 - senkron/ucuz maliyet snapshot'ı: yalnızca gerçek bir değişiklik
            // varsa (ilk kez set ediliyor VEYA önceki değerden farklı) yazılır.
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
        /// Belirtilen şubedeki varyant maliyetini bilinmez duruma getirir (ör. o şubede bu varyantı
        /// hesaplayan son reçete silindiğinde). Hiç kayıt yoksa no-op.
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
        /// bkz. REST-178 - bir reçete silinirken, o reçetenin maliyet KAYNAĞI OLDUĞU (tenant
        /// geneli/şubeye özel farkı olmadan, `SourceRecipeId` üzerinden GERÇEKTEN izlenen) TÜM
        /// şubelerin maliyetini temizler. Eskiden yalnızca şubeye özel reçetelerde
        /// `recipe.OrganizationUnitIds` üzerinden temizlik yapılabiliyordu (tenant geneli reçete
        /// için hangi şubelerin maliyeti bu reçeteden geldiği izlenmiyordu) - artık kaynak
        /// doğrudan sorgulanabildiğinden bu ayrım gerekmiyor.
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
        /// bkz. REST-179 - ambient şubede varyanta elle eklenen alerjen(ler)/çapraz bulaşma uyarısı.
        /// Satır yoksa (bu varyant bu şubede hiç maliyet/satış kaydı almamışsa bile) oluşturulur -
        /// `UpdateProductCostForOrganizationUnitAsync` İLE AYNI "satırın varlığı satışa açık
        /// anlamına gelmez" deseni.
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
        /// bkz. REST-181 - Product.TaxRate (override) → ProductCategory.TaxRate (kategori
        /// varsayılanı) → ProductSettings.DefaultTaxRatePercentage (tenant ayarı, her zaman bir
        /// değeri var) zincirinden şu an fiilen geçerli KDV oranını çözer. Currency alanının
        /// CreateProductAsync'teki aynı 2 katmanlı (ürün ?? ayar) çözümlemesinin kategori katmanı
        /// eklenmiş hali. Kategori FindAsync ile (GetAsync DEĞİL) okunur - kategori ürün
        /// oluşturulduktan SONRA silinmiş olabilir (ProductCategoryAppService.DeleteAsync, kendisine
        /// bağlı ÜRÜN var mı diye kontrol etmiyor, yalnızca alt kategori var mı diye), bu durumda
        /// hata fırlatmak yerine ayar varsayılanına düşülür.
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
        /// Zaten yüklenmiş bir varyant üzerinde fiyatı ayarlar. organizationUnitId verilirse o
        /// şubenin güncel maliyetine göre kar marjı doğrulanır; verilmezse (veya o şubede henüz
        /// maliyet hesaplanmamışsa) doğrulama atlanır.
        ///
        /// bkz. REST-181 - kâr marjı NET fiyat üzerinden hesaplanır: newPrice artık HER ZAMAN BRÜT
        /// (KDV dahil), cost ise hep NET kalmıştı (Faz 2) - ikisini doğrudan karşılaştırmak marjı
        /// KDV oranı kadar yüksek gösterip düşük marjlı ürünlerin kontrolü yanlışlıkla geçmesine
        /// yol açıyordu (bugün canlıda mevcut hata). netPrice = newPrice / (1 + taxRate/100).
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
        /// bkz. REST-181/REST-180 - SetProductPriceAsync (varyantın kendi varsayılan fiyatı) ve
        /// SetVariantPriceForChannelAsync (şube+kanal override'ı) arasında PAYLAŞILAN marj doğrulama
        /// mantığı - ikisi de "bu grossPrice, bu cost için yeterli marj mı" sorusunu AYNI şekilde
        /// (net fiyat üzerinden, REST-181) cevaplıyor.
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
        /// bkz. REST-180 - varyant+şube+kanal → varyant+şube (kanaldan bağımsız) → ProductVariant.Price
        /// (varsayılan) zincirinden şu an fiilen geçerli satış fiyatını çözer.
        /// </summary>
        public async Task<decimal> GetEffectivePriceAsync(ProductVariant variant, Guid organizationUnitId, SalesChannel? salesChannel)
        {
            var overridePrice = await _productVariantPriceRepository.FindEffectiveAsync(variant.Id, organizationUnitId, salesChannel);
            return overridePrice?.Price ?? variant.Price;
        }

        /// <summary>
        /// bkz. REST-180 - belirtilen varyant+şube+kanal (salesChannel=null ise "bu şubede tüm
        /// kanallar") kombinasyonu için fiyat tanımlar/günceller (upsert - aynı anahtarla ikinci
        /// çağrı YENİ satır AÇMAZ, var olanı günceller). Marj doğrulaması o ŞUBENİN
        /// ProductOrganizationUnit.Cost'uyla yapılır - komisyon düşülmez (bkz. kapsam sınırı,
        /// ticket'ın kendi kararı).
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

        /// <summary>Bir şube+kanal fiyat override'ını kaldırır - fallback zincirinde bir alt katmana düşülür.</summary>
        public async Task DeleteVariantPriceAsync(Guid productVariantPriceId)
        {
            var price = await _productVariantPriceRepository.GetAsync(productVariantPriceId);
            await _productVariantPriceRepository.DeleteAsync(price);
        }

        #region Barcodes

        /// <summary>
        /// Varyanta barkod ekler. Tür verilmezse değerden çıkarılır (bkz. ProductBarcode.DetectType) -
        /// kullanıcıya tür seçtirmek gereksiz bir hata kaynağı. Aynı aktif barkod aynı kiracıda ikinci
        /// bir varyanta atanamaz; kontrol normalize edilmiş değer üzerinden yapılır, dolayısıyla UPC-A
        /// ve EAN-13 yazılışları AYNI barkod sayılır.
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

        /// <summary>Pasifleştirilen barkod satış aramasında dönmez ve değeri başka bir varyantta yeniden kullanılabilir hâle gelir.</summary>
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

        /// <summary>Varyant başına tek asıl barkod - diğerlerinin işareti temizlenir.</summary>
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
        /// Satış akışının araması: önce aktif barkod, bulunamazsa ProductVariant.Code'a düşülür
        /// (barkod tanımlanmamış ürünlerde kasiyerin varyant kodunu okutması/yazması eskiden beri
        /// çalışıyordu, bozulmamalı). Code eşleşmesinde çarpan her zaman 1'dir.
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
