using System.Threading.Tasks;
using Restaurant.Shared.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Shared.Security
{
    /// <summary>
    /// bkz. REST-232 - o anki (ambient/header ile seçili) şubenin hareketsizlik kilidi süresi.
    /// GetSettingsAsync BİLİNÇLİ olarak izin GEREKTİRMEZ - frontend'in otomatik kilit
    /// zamanlayıcısı bu değere HER oturum açmış kullanıcı için ihtiyaç duyar, yalnızca yöneticiler
    /// için değil. Yalnızca UpdateSettingsAsync izin ister.
    /// </summary>
    public interface IBranchSecuritySettingsAppService : IApplicationService
    {
        Task<BranchSecuritySettingsDto> GetSettingsAsync();

        Task<BranchSecuritySettingsDto> UpdateSettingsAsync(UpdateBranchSecuritySettingsDto input);
    }
}
