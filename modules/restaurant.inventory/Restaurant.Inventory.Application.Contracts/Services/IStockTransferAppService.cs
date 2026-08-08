using System;
using System.Threading.Tasks;
using Restaurant.Inventory.Dtos.StockTransferDtos;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Inventory.Services
{
    public interface IStockTransferAppService : IApplicationService
    {
        Task<StockTransferDto> GetAsync(Guid id);

        Task<PagedResultDto<StockTransferDto>> GetListAsync(GetStockTransferListDto input);

        Task<StockTransferDto> CreateAsync(CreateStockTransferDto input);

        Task<StockTransferDto> SendAsync(Guid id);

        Task<StockTransferDto> ReceiveAsync(Guid id, ReceiveStockTransferDto input);

        Task<StockTransferDto> CancelAsync(Guid id);
    }
}
