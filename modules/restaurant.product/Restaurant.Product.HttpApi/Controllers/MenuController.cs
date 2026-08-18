using Microsoft.AspNetCore.Mvc;
using Restaurant.Products.Dtos;
using Restaurant.Products.Services;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Products.Controllers
{
    /// <summary>bkz. REST-184 - menülerin (paylaşılan master data) CRUD'u. ModifierGroupController İLE AYNI desen.</summary>
    [Area(ProductRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = ProductRemoteServiceConsts.RemoteServiceName)]
    [Route("api/menus")]
    public class MenuController : AbpControllerBase
    {
        private readonly IMenusAppService _menusAppService;

        public MenuController(IMenusAppService menusAppService)
        {
            _menusAppService = menusAppService;
        }

        [HttpGet]
        public async Task<List<MenuDto>> GetListAsync()
        {
            return await _menusAppService.GetListAsync();
        }

        [HttpGet("{id}")]
        public async Task<MenuDto> GetAsync(Guid id)
        {
            return await _menusAppService.GetAsync(id);
        }

        [HttpPost]
        public async Task<MenuDto> CreateAsync([FromBody] CreateOrUpdateMenuDto input)
        {
            return await _menusAppService.CreateAsync(input);
        }

        [HttpPut("{id}")]
        public async Task<MenuDto> UpdateAsync(Guid id, [FromBody] CreateOrUpdateMenuDto input)
        {
            return await _menusAppService.UpdateAsync(id, input);
        }

        [HttpDelete("{id}")]
        public async Task DeleteAsync(Guid id)
        {
            await _menusAppService.DeleteAsync(id);
        }

        [HttpPost("{id}/activate")]
        public async Task<MenuDto> ActivateAsync(Guid id)
        {
            return await _menusAppService.ActivateAsync(id);
        }

        [HttpPost("{id}/deactivate")]
        public async Task<MenuDto> DeactivateAsync(Guid id)
        {
            return await _menusAppService.DeactivateAsync(id);
        }
    }
}
