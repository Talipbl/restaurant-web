using Restaurant.Inventory.Dtos.SupplierDtos;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Inventory.Services
{
    public interface ISupplierAppService : IApplicationService
    {
        /// <summary>
        /// Id'ye göre tedarikçi getir
        /// </summary>
        Task<SupplierDto> GetAsync(Guid id);

        /// <summary>
        /// Id'ye göre tedarikçiyi, verdiği malzeme fiyat listesiyle birlikte getir
        /// </summary>
        Task<SupplierDetailDto> GetDetailAsync(Guid id);

        /// <summary>
        /// Sayfalı tedarikçi listesi
        /// </summary>
        Task<PagedResultDto<SupplierDto>> GetListAsync(GetSupplierListDto input);

        /// <summary>
        /// Dropdown / lookup için hafif liste
        /// </summary>
        Task<List<SupplierLookupDto>> GetLookupAsync();

        /// <summary>
        /// Yeni tedarikçi oluştur
        /// </summary>
        Task<SupplierDto> CreateAsync(CreateSupplierDto input);

        /// <summary>
        /// Tedarikçi güncelle
        /// </summary>
        Task<SupplierDto> UpdateAsync(Guid id, UpdateSupplierDto input);

        /// <summary>
        /// Tedarikçi sil
        /// </summary>
        Task DeleteAsync(Guid id);

        /// <summary>
        /// Tedarikçiyi aktif et
        /// </summary>
        Task<SupplierDto> ActivateAsync(Guid id);

        /// <summary>
        /// Tedarikçiyi pasif et
        /// </summary>
        Task<SupplierDto> DeactivateAsync(Guid id);
    }
}
