using System.Threading.Tasks;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Permissions;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Shared.Organizations
{
    /// <summary>
    /// Seçili şubenin iş günü yönetimi için servis. İş günü açma/kapama ve geçmiş iş günü kayıtlarını listeleme işlemleri sağlar. 
    /// İş günü açma/kapama işlemleri için yetki gerekir (bkz. <see cref="SharedPermissions.BusinessDay.ManageSettings"/>).
    /// </summary>
    public interface IBusinessDayAppService : IApplicationService
    {
        /// <summary>O anki açık iş günü, yoksa null.</summary>
        Task<BusinessDayDto?> GetCurrentAsync();

        /// <summary>
        /// Geçmiş iş günü kayıtları
        /// </summary>
        /// <returns>Geçmiş iş günü kayıtları. En yeni önce gelir.</returns>
        Task<PagedResultDto<BusinessDayDto>> GetListAsync(PagedAndSortedResultRequestDto input);

        /// <summary>
        /// Şubeyi bugünün iş günü için açar. Önceki gün kapatılmadan yenisi açılamaz.
        /// </summary>
        Task<BusinessDayDto> OpenAsync();

        /// <summary>
        /// Açık iş gününü kapatır. Açık adisyon ve kasa oturumu varken reddedilir.
        /// </summary>
        Task<BusinessDayDto> CloseAsync();
                
        Task<BranchDaySettingsDto> GetSettingsAsync();

        /// <summary>
        /// Seçili şubenin iş günü ayarlarını günceller. Yetki gerekir (bkz. <see cref="SharedPermissions.BusinessDay.ManageSettings"/>).
        /// </summary>
        /// <param name="input"></param>
        /// <returns></returns>
        Task<BranchDaySettingsDto> UpdateSettingsAsync(UpdateBranchDaySettingsDto input);
    }
}
