using Microsoft.AspNetCore.Mvc;
using Restaurant.Order.Dtos;
using Restaurant.Order.Services;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Order.Controllers
{
    /// <summary>
    /// Masa TANIMLAMA uç noktaları — yalnız bulut host'unda yayınlanır (bkz. REST-325).
    /// POS'un okuma yüzeyi <see cref="TableController"/>'dadır ve kutuda da yayınlanır.
    ///
    /// <para>
    /// Route öneki bilinçli olarak aynıdır (<c>api/order/tables</c>): istemci sözleşmesi
    /// değişmez, değişen yalnız hangi fiilin hangi assembly'de yayınlandığıdır.
    /// </para>
    /// </summary>
    [Area(OrderRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = OrderRemoteServiceConsts.RemoteServiceName)]
    [Route("api/order/tables")]
    public class TableAdminController : AbpControllerBase
    {
        private readonly ITableAppService _tableAppService;

        public TableAdminController(ITableAppService tableAppService)
        {
            _tableAppService = tableAppService;
        }

        /// <summary>
        /// Aktif şubede yeni bir masa oluşturur.
        /// </summary>
        [HttpPost]
        public async Task<TableDto> CreateAsync([FromBody] CreateTableDto input)
        {
            return await _tableAppService.CreateAsync(input);
        }

        /// <summary>
        /// Belirtilen kimliğe sahip masayı günceller.
        /// </summary>
        [HttpPut("{id}")]
        public async Task<TableDto> UpdateAsync(Guid id, [FromBody] UpdateTableDto input)
        {
            return await _tableAppService.UpdateAsync(id, input);
        }

        /// <summary>
        /// Belirtilen kimliğe sahip masayı siler.
        /// </summary>
        [HttpDelete("{id}")]
        public async Task DeleteAsync(Guid id)
        {
            await _tableAppService.DeleteAsync(id);
        }
    }
}
