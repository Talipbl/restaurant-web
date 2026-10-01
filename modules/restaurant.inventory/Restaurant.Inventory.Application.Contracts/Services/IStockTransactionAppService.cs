using Restaurant.Inventory.Dtos.StockTransactionDtos;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Inventory.Services
{
    public interface IStockTransactionAppService : IApplicationService
    {
        Task<PagedResultDto<StockTransactionDto>> GetListAsync(GetStockTransactionListDto input);

        /// <summary>
        /// Sale, Waste ve eksik Adjustment işlemleri FEFO nedeniyle birden fazla kayıt döndürebilir.
        /// Purchase, Return ve fazla Adjustment tek kayıt döner.
        /// </summary>
        Task<List<StockTransactionDto>> CreateAsync(CreateStockTransactionDto input);
    }
}
