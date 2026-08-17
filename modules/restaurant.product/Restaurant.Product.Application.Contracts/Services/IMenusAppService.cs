using Restaurant.Products.Dtos;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Restaurant.Products.Services
{
    /// <summary>
    /// bkz. REST-184 - Menu'lerin (paylaşılan master data) CRUD'u. IModifierGroupsAppService İLE
    /// AYNI iskelet.
    /// </summary>
    public interface IMenusAppService : IApplicationService
    {
        Task<List<MenuDto>> GetListAsync();

        Task<MenuDto> GetAsync(Guid id);

        Task<MenuDto> CreateAsync(CreateOrUpdateMenuDto input);

        Task<MenuDto> UpdateAsync(Guid id, CreateOrUpdateMenuDto input);

        Task DeleteAsync(Guid id);

        Task<MenuDto> ActivateAsync(Guid id);

        Task<MenuDto> DeactivateAsync(Guid id);
    }
}
