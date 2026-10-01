using Restaurant.Products.Dtos;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Restaurant.Products.Services
{
    /// <summary>
    /// Şube menü yönetimi için uygulama servisi arayüzü.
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
