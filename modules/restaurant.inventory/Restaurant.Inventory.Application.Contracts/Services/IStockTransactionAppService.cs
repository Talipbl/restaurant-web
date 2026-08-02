using Restaurant.Inventory.Dtos;
using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Inventory.Services
{
    public interface IStockTransactionAppService : IApplicationService
    {
        Task<PagedResultDto<StockTransactionDto>> GetListAsync(GetStockTransactionListDto input);

        Task<StockTransactionDto> CreateAsync(CreateStockTransactionDto input);
    }
}
