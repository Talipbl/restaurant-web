using Microsoft.AspNetCore.Mvc;
using Restaurant.Inventory.Dtos.StockCountDtos;
using Restaurant.Inventory.Services;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Inventory.Controllers
{
    /// <summary>
    /// Stok sayımlarının OKUNMASI — kutuya aktarılan geçmişin yerel ekranlarda görüntülenmesi
    /// için. Yazma fiilleri <c>StockCountAdminController</c>'dadır ve yalnız bulut
    /// host'unda yayınlanır (bkz. REST-325).
    ///
    /// <para>
    /// Kutuda stok YAZMASI yoktur: bu uçların hiçbiri <c>[SyncCommand]</c> taşımıyor,
    /// yani şubede üretilen belge buluta hiç gitmez. Şubede fiilen gerçekleşen stok
    /// işlemlerinin kutuya taşınması REST-329'un konusudur.
    /// </para>
    /// </summary>
    [Area(InventoryRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = InventoryRemoteServiceConsts.RemoteServiceName)]
    [Route("api/inventory/stock-counts")]
    public class StockCountController : AbpControllerBase
    {
        private readonly IStockCountAppService _stockCountAppService;

        public StockCountController(IStockCountAppService stockCountAppService)
        {
            _stockCountAppService = stockCountAppService;
        }

        /// <summary>
        /// Belirtilen kimliğe sahip stok sayım kaydını getirir.
        /// </summary>
        [HttpGet("{id}")]
        public async Task<StockCountDto> GetAsync(Guid id)
        {
            return await _stockCountAppService.GetAsync(id);
        }

        /// <summary>
        /// Filtreleme ve sayfalama kriterlerine göre stok sayımları listesini getirir.
        /// </summary>
        [HttpGet]
        public async Task<PagedResultDto<StockCountDto>> GetListAsync([FromQuery] GetStockCountListDto input)
        {
            return await _stockCountAppService.GetListAsync(input);
        }
    }
}
