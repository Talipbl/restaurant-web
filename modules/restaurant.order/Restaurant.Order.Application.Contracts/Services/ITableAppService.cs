using System;
using System.Threading.Tasks;
using Restaurant.Order.DTOs;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Order.Services
{
    public interface ITableAppService : IApplicationService
    {
        Task<TableDto> GetAsync(Guid id);

        Task<PagedResultDto<TableDto>> GetListAsync(GetTableListDto input);

        Task<TableDto> CreateAsync(CreateTableDto input);

        Task<TableDto> UpdateAsync(Guid id, UpdateTableDto input);

        Task DeleteAsync(Guid id);
    }
}
