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
        /// Get table by ID
        /// </summary>
        [HttpGet("{id}")]
        public async Task<TableDto> GetAsync(Guid id)
        {
            return await _tableAppService.GetAsync(id);
        }

        /// <summary>
        /// Get table list with filtering and paging
        /// </summary>
        [HttpGet]
        public async Task<PagedResultDto<TableDto>> GetListAsync([FromQuery] GetTableListDto input)
        {
            return await _tableAppService.GetListAsync(input);
        }

        /// <summary>
        /// Create a new table in the current (ambient) branch
        /// </summary>
        [HttpPost]
        public async Task<TableDto> CreateAsync([FromBody] CreateTableDto input)
        {
            return await _tableAppService.CreateAsync(input);
        }

        /// <summary>
        /// Update an existing table
        /// </summary>
        [HttpPut("{id}")]
        public async Task<TableDto> UpdateAsync(Guid id, [FromBody] UpdateTableDto input)
        {
            return await _tableAppService.UpdateAsync(id, input);
        }

        /// <summary>
        /// Delete a table
        /// </summary>
        [HttpDelete("{id}")]
        public async Task DeleteAsync(Guid id)
        {
            await _tableAppService.DeleteAsync(id);
        }
    }
}
