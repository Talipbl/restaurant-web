using System;
using System.Threading.Tasks;
using Restaurant.Inventory.Dtos.SupplierReturnDtos;
using System.Collections.Generic;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Inventory.Services
{
    /// <summary>
    /// Tedarikçiye iade işlemlerini yönetir.
    /// </summary>
    public interface ISupplierReturnAppService : IApplicationService
    {
        Task<SupplierReturnDto> GetAsync(Guid id);

        Task<PagedResultDto<SupplierReturnDto>> GetListAsync(GetSupplierReturnListDto input);

        /// <summary>
        /// Tek adımda: belgeyi oluşturur, iade edilen miktarın bağlı GoodsReceiptLine'ın kabul
        /// edilen miktarını (bu VEYA başka belgelerdeki önceki iadelerle TOPLAMDA) aşmadığını
        /// doğrular, InventoryManager.ReturnStockToSupplierAsync üzerinden stok/maliyeti günceller.
        /// </summary>
        Task<SupplierReturnDto> CreateAsync(CreateSupplierReturnDto input);

        /// <summary>Tedarikçi bazında iade tutarı özeti döner.</summary>
        Task<List<SupplierReturnSupplierSummaryDto>> GetSummaryBySupplierAsync(GetSupplierReturnSummaryDto input);
    }
}
