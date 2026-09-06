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
    /// Tedarikçi satınalma siparişlerinin yaşam döngüsünü (oluşturma, onay, gönderme, kapatma ve iptal) yöneten HTTP uç noktaları.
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

        /// <summary>
        /// Yeni bir satınalma siparişi oluşturur (taslak durumunda).
        /// </summary>
        [HttpPost]
        public async Task<PurchaseOrderDto> CreateAsync([FromBody] CreatePurchaseOrderDto input)
        {
            return await _purchaseOrderAppService.CreateAsync(input);
        }

        /// <summary>
        /// Satınalma siparişinin üst bilgilerini (tarih, tedarikçi, açıklama vb.) günceller.
        /// </summary>
        [HttpPut("{id}/header")]
        public async Task<PurchaseOrderDto> UpdateHeaderAsync(Guid id, [FromBody] UpdatePurchaseOrderHeaderDto input)
        {
            return await _purchaseOrderAppService.UpdateHeaderAsync(id, input);
        }

        /// <summary>
        /// Satınalma siparişine yeni bir malzeme satırı ekler.
        /// </summary>
        [HttpPost("{id}/lines")]
        public async Task<PurchaseOrderDto> AddLineAsync(Guid id, [FromBody] AddPurchaseOrderLineDto input)
        {
            return await _purchaseOrderAppService.AddLineAsync(id, input);
        }

        /// <summary>
        /// Satınalma siparişindeki belirtilen satırı günceller.
        /// </summary>
        [HttpPut("{id}/lines/{lineId}")]
        public async Task<PurchaseOrderDto> UpdateLineAsync(Guid id, int lineId, [FromBody] UpdatePurchaseOrderLineDto input)
        {
            return await _purchaseOrderAppService.UpdateLineAsync(id, lineId, input);
        }

        /// <summary>
        /// Satınalma siparişinden belirtilen satırı kaldırır.
        /// </summary>
        [HttpDelete("{id}/lines/{lineId}")]
        public async Task<PurchaseOrderDto> RemoveLineAsync(Guid id, int lineId)
        {
            return await _purchaseOrderAppService.RemoveLineAsync(id, lineId);
        }

        /// <summary>
        /// Belirtilen kimliğe sahip satınalma siparişini siler (yalnızca taslak durumunda).
        /// </summary>
        [HttpDelete("{id}")]
        public async Task DeleteAsync(Guid id)
        {
            await _purchaseOrderAppService.DeleteAsync(id);
        }

        /// <summary>
        /// Satınalma siparişini onaya sunar.
        /// </summary>
        [HttpPost("{id}/submit-for-approval")]
        public async Task<PurchaseOrderDto> SubmitForApprovalAsync(Guid id)
        {
            return await _purchaseOrderAppService.SubmitForApprovalAsync(id);
        }

        /// <summary>
        /// Satınalma siparişini onaylar.
        /// </summary>
        [HttpPost("{id}/approve")]
        public async Task<PurchaseOrderDto> ApproveAsync(Guid id)
        {
            return await _purchaseOrderAppService.ApproveAsync(id);
        }

        /// <summary>
        /// Onay bekleyen satınalma siparişini yeniden taslak durumuna geri çeker.
        /// </summary>
        [HttpPost("{id}/revert-to-draft")]
        public async Task<PurchaseOrderDto> RevertToDraftAsync(Guid id)
        {
            return await _purchaseOrderAppService.RevertToDraftAsync(id);
        }

        /// <summary>
        /// Satınalma siparişinin tedarikçiye gönderildiğini işaretler.
        /// </summary>
        [HttpPost("{id}/mark-as-sent")]
        public async Task<PurchaseOrderDto> MarkAsSentAsync(Guid id)
        {
            return await _purchaseOrderAppService.MarkAsSentAsync(id);
        }

        /// <summary>
        /// Satınalma siparişini kapatır.
        /// </summary>
        [HttpPost("{id}/close")]
        public async Task<PurchaseOrderDto> CloseAsync(Guid id)
        {
            return await _purchaseOrderAppService.CloseAsync(id);
        }

        /// <summary>
        /// Satınalma siparişini iptal eder.
        /// </summary>
        [HttpPost("{id}/cancel")]
        public async Task<PurchaseOrderDto> CancelAsync(Guid id)
        {
            return await _purchaseOrderAppService.CancelAsync(id);
        }
    }
}
