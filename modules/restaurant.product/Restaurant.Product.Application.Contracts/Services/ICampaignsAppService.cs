using Restaurant.Products.Dtos;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Restaurant.Products.Services
{
    /// <summary>
    /// bkz. REST-185 - Campaign'lerin (paylaşılan master data) CRUD'u. IMenusAppService İLE AYNI iskelet.
    /// </summary>
    public interface ICampaignsAppService : IApplicationService
    {
        Task<List<CampaignDto>> GetListAsync();

        Task<CampaignDto> GetAsync(Guid id);

        Task<CampaignDto> CreateAsync(CreateOrUpdateCampaignDto input);

        Task<CampaignDto> UpdateAsync(Guid id, CreateOrUpdateCampaignDto input);

        Task DeleteAsync(Guid id);

        Task<CampaignDto> ActivateAsync(Guid id);

        Task<CampaignDto> DeactivateAsync(Guid id);
    }
}
