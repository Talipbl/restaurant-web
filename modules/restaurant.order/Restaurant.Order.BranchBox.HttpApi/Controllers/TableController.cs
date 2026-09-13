using Microsoft.AspNetCore.Mvc;
using Restaurant.Order.Dtos;
using Restaurant.Order.Services;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Order.Controllers
{
    /// <summary>
    /// Masaların POS yüzeyi. Masa TANIMLAMA fiilleri <c>TableAdminController</c>'dadır ve
    /// yalnız bulut host'unda yayınlanır (bkz. REST-325).
    ///
    /// <para>
    /// Masa, katalog snapshot'ıyla kutuya inen bulut verisidir
    /// (<c>CatalogSyncAppService.LoadTablesAsync</c>). Kutuda tanımlanan bir masa buluta hiç
    /// gitmez ve bir sonraki snapshot'ta ezilir; bu yüzden kutu masaları yalnız okur.
    /// </para>
    /// </summary>
    [Area(OrderRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = OrderRemoteServiceConsts.RemoteServiceName)]
    [Route("api/order/tables")]
    public class TableController : AbpControllerBase
    {
        private readonly ITableAppService _tableAppService;

        public TableController(ITableAppService tableAppService)
        {
            _tableAppService = tableAppService;
        }

        /// <summary>
        /// Belirtilen kimliğe sahip masanın detaylarını getirir.
        /// </summary>
        [HttpGet("{id}")]
        public async Task<TableDto> GetAsync(Guid id)
        {
            return await _tableAppService.GetAsync(id);
        }

        /// <summary>
        /// Filtreleme ve sayfalama kriterlerine göre masa listesini getirir.
        /// </summary>
        [HttpGet]
        public async Task<PagedResultDto<TableDto>> GetListAsync([FromQuery] GetTableListDto input)
        {
            return await _tableAppService.GetListAsync(input);
        }
    }
}
