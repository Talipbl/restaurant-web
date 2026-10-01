using Restaurant.Shared.Dtos;
using Restaurant.Shared.Samples.Dtos;
using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Shared.Samples
{
    /// <summary>
    /// IOrganizationUnitAppService arayüzü, organizasyon birimleri ile ilgili işlemleri tanımlar. Bu arayüz, organizasyon birimlerini yönetmek, kullanıcıları eklemek veya kaldırmak ve organizasyon birimlerinin hiyerarşisini sorgulamak için gerekli yöntemleri içerir.
    /// </summary>
    public interface IOrganizationUnitAppService : IApplicationService
    {
        Task<OrganizationUnitDto> GetAsync(Guid id);
        Task<PagedResultDto<OrganizationUnitDto>> GetListAsync(GetOrganizationUnitInput input);
        Task<ListResultDto<OrganizationUnitDto>> GetChildrenAsync(Guid? parentId);
        Task<ListResultDto<OrganizationUnitDto>> GetRootListAsync();

        /// <summary>
        /// Yeni bir organizasyon birimi oluşturur. Bu işlem, organizasyon birimi sayısının belirli bir kota sınırını aşmamasını sağlar.
        /// </summary>
        Task<OrganizationUnitDto> CreateAsync(CreateOrganizationUnitDto input);
        Task<OrganizationUnitDto> UpdateAsync(Guid id, UpdateOrganizationUnitDto input);
        Task DeleteAsync(Guid id);
        Task<OrganizationUnitDto> MoveAsync(Guid id, MoveOrganizationUnitDto input);

        Task<PagedResultDto<OrganizationUnitUserDto>> GetUsersAsync(GetOrganizationUnitUsersInput input);
        Task<PagedResultDto<UserLookupDto>> GetAvailableUsersAsync(GetOrganizationUnitUsersInput input);
        Task AddUserAsync(Guid organizationUnitId, AddUserToOrganizationUnitDto input);
        Task RemoveUserAsync(Guid organizationUnitId, Guid userId);
    }
}
