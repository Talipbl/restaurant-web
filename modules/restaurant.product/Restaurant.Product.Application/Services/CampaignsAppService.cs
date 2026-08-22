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
    /// bkz. REST-185 - Campaign'lerin (paylaşılan master data) CRUD'u. MenusAppService İLE AYNI
    /// desen, ama DAHA BASİT: ProductVariants/Categories/Menus/OrganizationUnits/SalesChannels'ın
    /// HEPSİ owned koleksiyon (MenuItem gibi bağımsız bir aggregate/repository YOK) - tek
    /// UpdateAsync ile birlikte kaydedilir, ayrı bir insert/delete döngüsüne gerek yok.
    /// </summary>
    public class CampaignsAppService : ApplicationService, ICampaignsAppService
    {
        private readonly IRepository<Campaign, Guid> _campaignRepository;

        public CampaignsAppService(IRepository<Campaign, Guid> campaignRepository)
        {
            _campaignRepository = campaignRepository;
        }

        public async Task<List<CampaignDto>> GetListAsync()
        {
            var campaigns = await _campaignRepository.GetListAsync(includeDetails: true);
            return campaigns.OrderBy(c => c.DisplayOrder).Select(MapToDto).ToList();
        }

        public async Task<CampaignDto> GetAsync(Guid id)
        {
            var campaign = await _campaignRepository.GetAsync(id, includeDetails: true);
            return MapToDto(campaign);
        }

        [Authorize(Policy = ProductPermissions.Products.Create)]
        public async Task<CampaignDto> CreateAsync(CreateOrUpdateCampaignDto input)
        {
            await EnsureCodeIsUniqueAsync(input.Code, excludingId: null);

            var campaign = new Campaign(
                GuidGenerator.Create(), input.Name, input.Code,
                (CampaignDiscountType)input.DiscountType, input.DiscountValue, input.DisplayOrder);
            ApplyInput(campaign, input);

            await _campaignRepository.InsertAsync(campaign);

            return MapToDto(campaign);
        }

        [Authorize(Policy = ProductPermissions.Products.Update)]
        public async Task<CampaignDto> UpdateAsync(Guid id, CreateOrUpdateCampaignDto input)
        {
            var campaign = await _campaignRepository.GetAsync(id, includeDetails: true);

            await EnsureCodeIsUniqueAsync(input.Code, excludingId: id);

            campaign.SetName(input.Name);
            campaign.SetCode(input.Code);
            campaign.SetDisplayOrder(input.DisplayOrder);
            ApplyInput(campaign, input);

            await _campaignRepository.UpdateAsync(campaign);

            return MapToDto(campaign);
        }

        [Authorize(Policy = ProductPermissions.Products.Delete)]
        public async Task DeleteAsync(Guid id)
        {
            await _campaignRepository.DeleteAsync(id);
        }

        [Authorize(Policy = ProductPermissions.Products.Update)]
        public async Task<CampaignDto> ActivateAsync(Guid id)
        {
            var campaign = await _campaignRepository.GetAsync(id, includeDetails: true);
            campaign.Activate();
            await _campaignRepository.UpdateAsync(campaign);
            return MapToDto(campaign);
        }

        [Authorize(Policy = ProductPermissions.Products.Update)]
        public async Task<CampaignDto> DeactivateAsync(Guid id)
        {
            var campaign = await _campaignRepository.GetAsync(id, includeDetails: true);
            campaign.Deactivate();
            await _campaignRepository.UpdateAsync(campaign);
            return MapToDto(campaign);
        }

        private void ApplyInput(Campaign campaign, CreateOrUpdateCampaignDto input)
        {
            campaign.SetDiscount((CampaignDiscountType)input.DiscountType, input.DiscountValue);
            campaign.SetSchedule(input.StartTime, input.EndTime, (MenuDaysOfWeek)input.ApplicableDays, input.ValidFrom, input.ValidTo);
            campaign.SetOrganizationUnits(input.OrganizationUnitIds ?? new List<Guid>(), GuidGenerator);
            campaign.SetSalesChannels((input.SalesChannels ?? new List<int>()).Select(c => (SalesChannel)c));
            campaign.SetProductVariants(input.ProductVariantIds ?? new List<Guid>(), GuidGenerator);
            campaign.SetCategories(input.CategoryIds ?? new List<Guid>(), GuidGenerator);
            campaign.SetMenus(input.MenuIds ?? new List<Guid>(), GuidGenerator);
        }

        private async Task EnsureCodeIsUniqueAsync(string code, Guid? excludingId)
        {
            var exists = await _campaignRepository.AnyAsync(c => c.Code == code && c.Id != excludingId);
            if (exists)
            {
                throw new BusinessException(ProductErrorCodes.DuplicateCampaignCode)
                    .WithData("Code", code);
            }
        }

        private static CampaignDto MapToDto(Campaign campaign)
        {
            return new CampaignDto
            {
                Id = campaign.Id,
                Name = campaign.Name,
                Code = campaign.Code,
                DiscountType = (int)campaign.DiscountType,
                DiscountValue = campaign.DiscountValue,
                StartTime = campaign.StartTime,
                EndTime = campaign.EndTime,
                ApplicableDays = (int)campaign.ApplicableDays,
                ValidFrom = campaign.ValidFrom,
                ValidTo = campaign.ValidTo,
                IsActive = campaign.IsActive,
                DisplayOrder = campaign.DisplayOrder,
                OrganizationUnitIds = campaign.OrganizationUnitIds.ToList(),
                SalesChannels = campaign.ApplicableChannels.Select(c => (int)c).ToList(),
                ProductVariantIds = campaign.ProductVariantIds.ToList(),
                CategoryIds = campaign.CategoryIds.ToList(),
                MenuIds = campaign.MenuIds.ToList()
            };
        }
    }
}
