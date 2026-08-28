using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Restaurant.Products.Dtos;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Products.Services
{
    /// <summary>bkz. REST-218 - şube bazında tanımlanan gelir merkezi (bar/mutfak/vb) yönetimi.</summary>
    public interface IDepartmentAppService : IApplicationService
    {
        Task<DepartmentDto> GetAsync(Guid id);

        Task<PagedResultDto<DepartmentDto>> GetListAsync(GetDepartmentListInput input);

        Task<List<DepartmentLookupDto>> GetLookupAsync();

        Task<DepartmentDto> CreateAsync(CreateDepartmentDto input);

        Task<DepartmentDto> UpdateAsync(Guid id, UpdateDepartmentDto input);

        /// <summary>Bağlı (DepartmentId ile eşleşen) bir ProductVariant varsa reddedilir.</summary>
        Task DeleteAsync(Guid id);

        Task<DepartmentDto> ActivateAsync(Guid id);

        Task<DepartmentDto> DeactivateAsync(Guid id);

        /// <summary>
        /// bkz. REST-219 - gün sonu (Z) raporunun departman kırılımı için Order modülünün ciro
        /// döndürdüğü varyantları departmana çözer (cross-module). Departmanı olmayan/silinmiş bir
        /// varyant için DepartmentId=null döner - "atanmamış" sessizce bir varsayılana düşürülmez.
        /// Verilmeyen (sonuçta hiç satırı olmayan) bir productVariantId için listede satır YOKTUR.
        /// </summary>
        Task<List<VariantDepartmentDto>> GetVariantDepartmentsAsync(List<Guid> productVariantIds);
    }
}
