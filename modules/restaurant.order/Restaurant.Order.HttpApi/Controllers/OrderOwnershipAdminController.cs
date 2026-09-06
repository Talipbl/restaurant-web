using Microsoft.AspNetCore.Mvc;
using Restaurant.Order.Dtos;
using Restaurant.Order.Services;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Order.Controllers;

/// <summary>
/// Buluta ait sipariş sahipliği yönetim yüzeyi. Route bilinçli olarak BranchBox'ın
/// <c>/api/order/orders</c> satış beyaz listesinin dışındadır.
/// </summary>
[Area(OrderRemoteServiceConsts.ModuleName)]
[RemoteService(Name = OrderRemoteServiceConsts.RemoteServiceName)]
[Route("api/order-admin/orders")]
public class OrderOwnershipAdminController : AbpControllerBase
{
    private readonly IOrderAppService _orderAppService;

    public OrderOwnershipAdminController(IOrderAppService orderAppService)
    {
        _orderAppService = orderAppService;
    }

    /// <summary>
    /// Siparişin sahipliğini (atanmış personel/kullanıcı) başka bir kullanıcıya devreder.
    /// </summary>
    [HttpPost("{id}/ownership/transfer")]
    public Task<OrderDto> TransferOwnershipAsync(Guid id, [FromBody] TransferOrderOwnershipDto input)
    {
        return _orderAppService.TransferOwnershipAsync(id, input);
    }
}
