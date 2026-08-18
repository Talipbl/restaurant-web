using Microsoft.AspNetCore.Authorization;
using Restaurant.Inventory.Dtos.AllergenDtos;
using Restaurant.Inventory.Permissions;
using Restaurant.Products.Services;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Restaurant.Inventory.Services
{
    /// <summary>bkz. REST-179 - ürün alerjen/nutrisyon bilgisi (türetilen ∪ elle eklenen, şubeye özel).</summary>
    [Authorize(Policy = InventoryPermissions.Allergens.View)]
    public class AllergenAppService : ApplicationService, IAllergenAppService
    {
        private readonly ProductAllergenResolver _resolver;
        private readonly ProductManager _productManager;
        private readonly ICurrentOrganizationUnit _currentOu;

        public AllergenAppService(
            ProductAllergenResolver resolver,
            ProductManager productManager,
            ICurrentOrganizationUnit currentOu)
        {
            _resolver = resolver;
            _productManager = productManager;
            _currentOu = currentOu;
        }

        public async Task<ProductAllergenInfoDto> GetProductAllergenInfoAsync(Guid productId)
        {
            var organizationUnitId = OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);

            // bkz. REST-203: alerjen bilgisi artık varyant bazlı - dışarıya (Products/Index.cshtml)
            // hâlâ productId sözleşmesi sunulur, içeride varsayılan varyanta çözülür (tek-varyantlı
            // ürünlerde "varyant" kullanıcı için görünmez bir kavram kalmalı).
            var defaultVariant = await _productManager.GetDefaultVariantAsync(productId);
            var resolution = await _resolver.ResolveAsync(defaultVariant.Id, organizationUnitId);

            return new ProductAllergenInfoDto
            {
                IsUnknown = resolution.IsUnknown,
                AllergenNames = AllergenTypeConverter.ToNames(resolution.AllergenTags),
                CrossContaminationNote = resolution.CrossContaminationNote,
                Nutrition = resolution.IsUnknown ? null : new NutritionInfoDto
                {
                    Calories = resolution.Calories,
                    Protein = resolution.Protein,
                    Fat = resolution.Fat,
                    Carbs = resolution.Carbs
                }
            };
        }

        [Authorize(Policy = InventoryPermissions.Allergens.ManageManualOverride)]
        public async Task UpdateManualAllergenInfoAsync(Guid productId, UpdateManualAllergenInfoDto input)
        {
            var organizationUnitId = OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);

            var defaultVariant = await _productManager.GetDefaultVariantAsync(productId);

            await _productManager.SetManualAllergenInfoAsync(
                defaultVariant.Id, organizationUnitId, AllergenTypeConverter.ToFlags(input.AllergenNames), input.CrossContaminationNote);
        }
    }
}
