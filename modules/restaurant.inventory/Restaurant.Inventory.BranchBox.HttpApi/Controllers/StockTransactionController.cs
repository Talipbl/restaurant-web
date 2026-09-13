using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Restaurant.Inventory.Dtos.StockTransactionDtos;
using Restaurant.Inventory.Services;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Inventory.Controllers
{
    /// <summary>
    /// Stok hareketlerinin OKUNMASI — kutuya aktarılan geçmişin yerel ekranlarda görüntülenmesi
    /// için. Yazma fiilleri <c>StockTransactionAdminController</c>'dadır ve yalnız bulut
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
    [Route("api/inventory/stock-transactions")]
    [Authorize]
    public class StockTransactionController : AbpControllerBase
    {
        private readonly IStockTransactionAppService _stockTransactionAppService;

        public StockTransactionController(IStockTransactionAppService stockTransactionAppService)
        {
            _stockTransactionAppService = stockTransactionAppService;
        }

        /// <summary>
        /// Filtreleme ve sayfalama kriterlerine göre stok hareketleri listesini getirir.
        /// </summary>
        [HttpGet]
        public async Task<PagedResultDto<StockTransactionDto>> GetListAsync(
            [FromQuery] GetStockTransactionListDto input)
        {
            return await _stockTransactionAppService.GetListAsync(input);
        }
    }
}
