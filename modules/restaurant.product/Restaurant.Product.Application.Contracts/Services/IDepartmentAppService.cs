using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Restaurant.Products.Dtos;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Products.Services
{
    /// <summary>
    /// Şube bazlı departman yönetimi için uygulama servisi. Departmanlar, ürün varyantlarını kategorize etmek ve raporlamak için kullanılır.
    /// </summary>
    public interface IDepartmentAppService : IApplicationService
    {
        Task<DepartmentDto> GetAsync(Guid id);

        Task<PagedResultDto<DepartmentDto>> GetListAsync(GetDepartmentListInput input);

        Task<List<DepartmentLookupDto>> GetLookupAsync();

        Task<DepartmentDto> CreateAsync(CreateDepartmentDto input);

        Task<DepartmentDto> UpdateAsync(Guid id, UpdateDepartmentDto input);

        Task DeleteAsync(Guid id);

        Task<DepartmentDto> ActivateAsync(Guid id);

        Task<DepartmentDto> DeactivateAsync(Guid id);

        /// <summary>
        /// Belirtilen ürün varyantlarının ait olduğu departmanları getirir.
        /// </summary>
        Task<List<VariantDepartmentDto>> GetVariantDepartmentsAsync(List<Guid> productVariantIds);
    }
}
