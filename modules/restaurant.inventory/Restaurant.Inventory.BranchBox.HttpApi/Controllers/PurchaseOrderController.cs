using Microsoft.AspNetCore.Mvc;
using Restaurant.Inventory.Dtos.PurchaseOrderDtos;
using Restaurant.Inventory.Services;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Inventory.Controllers
{
    /// <summary>
    /// Satınalma siparişlerinin OKUNMASI — kutuya aktarılan geçmişin yerel ekranlarda görüntülenmesi
    /// için. Yazma fiilleri <c>PurchaseOrderAdminController</c>'dadır ve yalnız bulut
    /// host'unda yayınlanır (bkz. REST-325).
    /// </summary>
    [Area(InventoryRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = InventoryRemoteServiceConsts.RemoteServiceName)]
    [Route("api/inventory/purchase-orders")]
    public class PurchaseOrderController : AbpControllerBase
    {
        private readonly IPurchaseOrderAppService _purchaseOrderAppService;

        public PurchaseOrderController(IPurchaseOrderAppService purchaseOrderAppService)
        {
            _purchaseOrderAppService = purchaseOrderAppService;
        }

        /// <summary>
        /// Belirtilen kimliğe sahip satınalma siparişini getirir.
        /// </summary>
        [HttpGet("{id}")]
        public async Task<PurchaseOrderDto> GetAsync(Guid id)
        {
            return await _purchaseOrderAppService.GetAsync(id);
        }

        /// <summary>
        /// Filtreleme ve sayfalama kriterlerine göre satınalma siparişleri listesini getirir.
        /// </summary>
        [HttpGet]
        public async Task<PagedResultDto<PurchaseOrderDto>> GetListAsync([FromQuery] GetPurchaseOrderListDto input)
        {
            return await _purchaseOrderAppService.GetListAsync(input);
        }
    }
}
