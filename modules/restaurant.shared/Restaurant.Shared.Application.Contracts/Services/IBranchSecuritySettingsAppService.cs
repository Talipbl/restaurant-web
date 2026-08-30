using System.Threading.Tasks;
using Restaurant.Shared.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Shared.Security
{
    /// <summary>
    /// Şubenin güvenlik ayarlarını yönetmek için uygulama servis arayüzü.
    /// </summary>
    public interface IBranchSecuritySettingsAppService : IApplicationService
    {
        Task<BranchSecuritySettingsDto> GetSettingsAsync();

        Task<BranchSecuritySettingsDto> UpdateSettingsAsync(UpdateBranchSecuritySettingsDto input);
    }
}
