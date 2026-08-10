using Restaurant.Inventory.Dtos;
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
        /// bkz. REST-176 - Sale/Waste/Adjustment-eksik tipleri artık FEFO ile birden fazla partiye
        /// bölünebildiğinden (her biri kendi StockTransaction satırı), birden fazla kayıt dönebilir.
        /// Purchase/Return/Adjustment-fazla her zaman TEK satır döner.
        /// </summary>
        Task<List<StockTransactionDto>> CreateAsync(CreateStockTransactionDto input);
    }
}
