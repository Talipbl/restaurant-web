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
    /// Restoran masalarının tanımlanması ve yönetimini sağlayan HTTP uç noktaları.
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
