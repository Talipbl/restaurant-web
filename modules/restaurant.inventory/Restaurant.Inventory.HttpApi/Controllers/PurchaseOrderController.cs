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

        [HttpGet("{id}")]
        public async Task<PurchaseOrderDto> GetAsync(Guid id)
        {
            return await _purchaseOrderAppService.GetAsync(id);
        }

        [HttpGet]
        public async Task<PagedResultDto<PurchaseOrderDto>> GetListAsync([FromQuery] GetPurchaseOrderListDto input)
        {
            return await _purchaseOrderAppService.GetListAsync(input);
        }

        [HttpPost]
        public async Task<PurchaseOrderDto> CreateAsync([FromBody] CreatePurchaseOrderDto input)
        {
            return await _purchaseOrderAppService.CreateAsync(input);
        }

        [HttpPut("{id}/header")]
        public async Task<PurchaseOrderDto> UpdateHeaderAsync(Guid id, [FromBody] UpdatePurchaseOrderHeaderDto input)
        {
            return await _purchaseOrderAppService.UpdateHeaderAsync(id, input);
        }

        [HttpPost("{id}/lines")]
        public async Task<PurchaseOrderDto> AddLineAsync(Guid id, [FromBody] AddPurchaseOrderLineDto input)
        {
            return await _purchaseOrderAppService.AddLineAsync(id, input);
        }

        [HttpPut("{id}/lines/{lineId}")]
        public async Task<PurchaseOrderDto> UpdateLineAsync(Guid id, int lineId, [FromBody] UpdatePurchaseOrderLineDto input)
        {
            return await _purchaseOrderAppService.UpdateLineAsync(id, lineId, input);
        }

        [HttpDelete("{id}/lines/{lineId}")]
        public async Task<PurchaseOrderDto> RemoveLineAsync(Guid id, int lineId)
        {
            return await _purchaseOrderAppService.RemoveLineAsync(id, lineId);
        }

        [HttpDelete("{id}")]
        public async Task DeleteAsync(Guid id)
        {
            await _purchaseOrderAppService.DeleteAsync(id);
        }

        [HttpPost("{id}/submit-for-approval")]
        public async Task<PurchaseOrderDto> SubmitForApprovalAsync(Guid id)
        {
            return await _purchaseOrderAppService.SubmitForApprovalAsync(id);
        }

        [HttpPost("{id}/approve")]
        public async Task<PurchaseOrderDto> ApproveAsync(Guid id)
        {
            return await _purchaseOrderAppService.ApproveAsync(id);
        }

        [HttpPost("{id}/revert-to-draft")]
        public async Task<PurchaseOrderDto> RevertToDraftAsync(Guid id)
        {
            return await _purchaseOrderAppService.RevertToDraftAsync(id);
        }

        [HttpPost("{id}/mark-as-sent")]
        public async Task<PurchaseOrderDto> MarkAsSentAsync(Guid id)
        {
            return await _purchaseOrderAppService.MarkAsSentAsync(id);
        }

        [HttpPost("{id}/close")]
        public async Task<PurchaseOrderDto> CloseAsync(Guid id)
        {
            return await _purchaseOrderAppService.CloseAsync(id);
        }

        [HttpPost("{id}/cancel")]
        public async Task<PurchaseOrderDto> CancelAsync(Guid id)
        {
            return await _purchaseOrderAppService.CancelAsync(id);
        }
    }
}
