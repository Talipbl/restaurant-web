using System;
using System.Threading.Tasks;
using Restaurant.Inventory.Dtos.SupplierReturnDtos;
using System.Collections.Generic;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Inventory.Services
{
    /// <summary>
    /// Tedarikçiye iade (bozuk/eksik mal) işlemlerini yönetir - bkz. REST-196.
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

        /// <summary>bkz. REST-196 - "iade tutarı tedarikçi bazında raporlanır" kriteri (cari hesap entegrasyonu kapsam dışı, yalnızca tutar).</summary>
        Task<List<SupplierReturnSupplierSummaryDto>> GetSummaryBySupplierAsync(GetSupplierReturnSummaryDto input);
    }
}
