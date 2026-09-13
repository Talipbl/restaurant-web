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
    /// <summary>
    /// Menülerin POS yüzeyi (yalnız okuma). Yönetim fiilleri <c>MenuAdminController</c>'dadır
    /// ve yalnız bulut host'unda yayınlanır (bkz. REST-325).
    /// </summary>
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

        /// <summary>
        /// Tanımlı tüm menülerin listesini getirir.
        /// </summary>
        [HttpGet]
        public async Task<List<MenuDto>> GetListAsync()
        {
            return await _menusAppService.GetListAsync();
        }

        /// <summary>
        /// Belirtilen kimliğe sahip menüyü getirir.
        /// </summary>
        [HttpGet("{id}")]
        public async Task<MenuDto> GetAsync(Guid id)
        {
            return await _menusAppService.GetAsync(id);
        }
    }
}
