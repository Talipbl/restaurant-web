using Microsoft.AspNetCore.Mvc;
using Restaurant.Inventory.Dtos.StockTransferDtos;
using Restaurant.Inventory.Services;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Inventory.Controllers
{
    /// <summary>
    /// Stok transferlerinin OKUNMASI — kutuya aktarılan geçmişin yerel ekranlarda görüntülenmesi
    /// için. Yazma fiilleri <c>StockTransferAdminController</c>'dadır ve yalnız bulut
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
    [Route("api/inventory/stock-transfers")]
    public class StockTransferController : AbpControllerBase
    {
        private readonly IStockTransferAppService _stockTransferAppService;

        public StockTransferController(IStockTransferAppService stockTransferAppService)
        {
            _stockTransferAppService = stockTransferAppService;
        }

        /// <summary>
        /// Belirtilen kimliğe sahip stok transfer kaydını getirir.
        /// </summary>
        [HttpGet("{id}")]
        public async Task<StockTransferDto> GetAsync(Guid id)
        {
            return await _stockTransferAppService.GetAsync(id);
        }

        /// <summary>
        /// Filtreleme ve sayfalama kriterlerine göre stok transferleri listesini getirir.
        /// </summary>
        [HttpGet]
        public async Task<PagedResultDto<StockTransferDto>> GetListAsync([FromQuery] GetStockTransferListDto input)
        {
            return await _stockTransferAppService.GetListAsync(input);
        }
    }
}
