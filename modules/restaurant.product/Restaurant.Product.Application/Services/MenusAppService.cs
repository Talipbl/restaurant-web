using Microsoft.AspNetCore.Authorization;
using Restaurant.Products.Dtos;
using Restaurant.Products.Entities;
using Restaurant.Products.Enums;
using Restaurant.Products.Permissions;
using Restaurant.Shared.Enums;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Products.Services
{
    /// <summary>
    /// bkz. REST-184 - Menu'lerin (paylaşılan master data) CRUD'u. ModifierGroupsAppService İLE AYNI
    /// desen, ama OrganizationUnits/SalesChannels/Items üçü de TAM REPLACE (Recipe.SetOrganizationUnits
    /// deseni - hiçbirinin ModifierGroup.Options'daki gibi korunması gereken ek durumu yok, bu yüzden
    /// EF owned-koleksiyon karışık ekle/güncelle bug riski YOK).
    /// </summary>
    public class MenusAppService : ApplicationService, IMenusAppService
    {
        private readonly IRepository<Menu, Guid> _menuRepository;
        private readonly IRepository<MenuItem, Guid> _menuItemRepository;
        private readonly IRepository<ProductVariant, Guid> _productVariantRepository;
        private readonly IRepository<Product, Guid> _productRepository;

        public MenusAppService(
            IRepository<Menu, Guid> menuRepository,
            IRepository<MenuItem, Guid> menuItemRepository,
            IRepository<ProductVariant, Guid> productVariantRepository,
            IRepository<Product, Guid> productRepository)
        {
            _menuRepository = menuRepository;
            _menuItemRepository = menuItemRepository;
            _productVariantRepository = productVariantRepository;
            _productRepository = productRepository;
        }

        public async Task<List<MenuDto>> GetListAsync()
        {
            var menus = await _menuRepository.GetListAsync(includeDetails: true);

            var dtos = new List<MenuDto>();
            foreach (var menu in menus.OrderBy(m => m.DisplayOrder))
            {
                dtos.Add(await MapToDtoAsync(menu));
            }

            return dtos;
        }

        public async Task<MenuDto> GetAsync(Guid id)
        {
            var menu = await _menuRepository.GetAsync(id, includeDetails: true);
            return await MapToDtoAsync(menu);
        }

        [Authorize(Policy = ProductPermissions.Products.Create)]
        public async Task<MenuDto> CreateAsync(CreateOrUpdateMenuDto input)
        {
            await EnsureCodeIsUniqueAsync(input.Code, excludingId: null);

            var menu = new Menu(GuidGenerator.Create(), input.Name, input.Code, input.DisplayOrder);
            ApplyInput(menu, input);

            await _menuRepository.InsertAsync(menu);

            await SetItemsAsync(menu.Id, input.ProductVariantIds);

            return await MapToDtoAsync(menu, input.ProductVariantIds);
        }

        [Authorize(Policy = ProductPermissions.Products.Update)]
        public async Task<MenuDto> UpdateAsync(Guid id, CreateOrUpdateMenuDto input)
        {
            var menu = await _menuRepository.GetAsync(id, includeDetails: true);

            await EnsureCodeIsUniqueAsync(input.Code, excludingId: id);

            menu.SetName(input.Name);
            menu.SetCode(input.Code);
            menu.SetDisplayOrder(input.DisplayOrder);
            ApplyInput(menu, input);

            await _menuRepository.UpdateAsync(menu);

            await SetItemsAsync(menu.Id, input.ProductVariantIds);

            return await MapToDtoAsync(menu, input.ProductVariantIds);
        }

        [Authorize(Policy = ProductPermissions.Products.Delete)]
        public async Task DeleteAsync(Guid id)
        {
            var items = await _menuItemRepository.GetListAsync(mi => mi.MenuId == id);
            foreach (var item in items)
            {
                await _menuItemRepository.DeleteAsync(item);
            }

            await _menuRepository.DeleteAsync(id);
        }

        [Authorize(Policy = ProductPermissions.Products.Update)]
        public async Task<MenuDto> ActivateAsync(Guid id)
        {
            var menu = await _menuRepository.GetAsync(id, includeDetails: true);
            menu.Activate();
            await _menuRepository.UpdateAsync(menu);
            return await MapToDtoAsync(menu);
        }

        [Authorize(Policy = ProductPermissions.Products.Update)]
        public async Task<MenuDto> DeactivateAsync(Guid id)
        {
            var menu = await _menuRepository.GetAsync(id, includeDetails: true);
            menu.Deactivate();
            await _menuRepository.UpdateAsync(menu);
            return await MapToDtoAsync(menu);
        }

        private void ApplyInput(Menu menu, CreateOrUpdateMenuDto input)
        {
            menu.SetSchedule(input.StartTime, input.EndTime, (MenuDaysOfWeek)input.ApplicableDays);
            menu.SetOrganizationUnits(input.OrganizationUnitIds ?? new List<Guid>(), GuidGenerator);
            menu.SetSalesChannels((input.SalesChannels ?? new List<int>()).Select(c => (SalesChannel)c));
        }

        /// <summary>bkz. Recipe.SetOrganizationUnits İLE AYNI tam-replace deseni - gönderilmeyen ProductVariantId'lerin MenuItem'ı silinir, yenileri eklenir.</summary>
        private async Task SetItemsAsync(Guid menuId, List<Guid> productVariantIds)
        {
            productVariantIds ??= new List<Guid>();

            var existingItems = await _menuItemRepository.GetListAsync(mi => mi.MenuId == menuId);
            var existingVariantIds = existingItems.Select(mi => mi.ProductVariantId).ToList();

            foreach (var item in existingItems.Where(mi => !productVariantIds.Contains(mi.ProductVariantId)))
            {
                await _menuItemRepository.DeleteAsync(item);
            }

            foreach (var variantId in productVariantIds.Except(existingVariantIds))
            {
                await _menuItemRepository.InsertAsync(new MenuItem(GuidGenerator.Create(), menuId, variantId));
            }
        }

        private async Task EnsureCodeIsUniqueAsync(string code, Guid? excludingId)
        {
            var exists = await _menuRepository.AnyAsync(m => m.Code == code && m.Id != excludingId);
            if (exists)
            {
                throw new BusinessException(ProductErrorCodes.DuplicateMenuCode)
                    .WithData("Code", code);
            }
        }

        private async Task<MenuDto> MapToDtoAsync(Menu menu, List<Guid>? productVariantIds = null)
        {
            var dto = new MenuDto
            {
                Id = menu.Id,
                Name = menu.Name,
                Code = menu.Code,
                StartTime = menu.StartTime,
                EndTime = menu.EndTime,
                ApplicableDays = (int)menu.ApplicableDays,
                IsActive = menu.IsActive,
                DisplayOrder = menu.DisplayOrder,
                OrganizationUnitIds = menu.OrganizationUnitIds.ToList(),
                SalesChannels = menu.ApplicableChannels.Select(c => (int)c).ToList()
            };

            var variantIds = productVariantIds
                ?? (await _menuItemRepository.GetListAsync(mi => mi.MenuId == menu.Id)).Select(mi => mi.ProductVariantId).ToList();

            if (variantIds.Count == 0)
            {
                return dto;
            }

            var variants = await _productVariantRepository.GetListAsync(v => variantIds.Contains(v.Id));
            var productIds = variants.Select(v => v.ProductId).Distinct().ToList();
            var productDict = (await _productRepository.GetListAsync(p => productIds.Contains(p.Id))).ToDictionary(p => p.Id);

            dto.Items = variants.Select(v => new MenuItemDto
            {
                ProductVariantId = v.Id,
                ProductVariantName = productDict.TryGetValue(v.ProductId, out var product)
                    ? BuildVariantDisplayName(product.Name, v.Name)
                    : v.Code,
                DisplayOrder = 0
            }).ToList();

            return dto;
        }

        private static string BuildVariantDisplayName(string? productName, string? variantName)
        {
            return variantName != null ? $"{productName} - {variantName}" : productName ?? string.Empty;
        }
    }
}
