using System.Threading.Tasks;
using Restaurant.Shared.Dtos;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Shared.Organizations
{
    /// <summary>
    /// bkz. REST-215 - o anki (ambient/header ile seçili) şube için iş günü açma/kapama ve gün
    /// başlangıç saati ayarı. Tüm metotlar X-OrganizationUnitId header'ından gelen şubeye göre
    /// çalışır (bkz. OrganizationUnitContextGuard).
    /// </summary>
    public interface IBusinessDayAppService : IApplicationService
    {
        /// <summary>O anki açık iş günü, yoksa null.</summary>
        Task<BusinessDayDto?> GetCurrentAsync();

        /// <summary>
        /// Geçmiş iş günü kayıtları (kim ne zaman açmış/kapatmış - bkz. REST-215 kabul kriteri),
        /// en yeni önce.
        /// </summary>
        Task<PagedResultDto<BusinessDayDto>> GetListAsync(PagedAndSortedResultRequestDto input);

        /// <summary>Şubeyi bugünün iş günü için açar. Önceki gün kapatılmadan yenisi açılamaz.</summary>
        Task<BusinessDayDto> OpenAsync();

        /// <summary>
        /// Açık iş gününü kapatır. Açık adisyon varken reddedilir (bkz.
        /// SharedErrorCodes.BusinessDayHasOpenOrders). Kasa oturumu ön koşulu henüz kasa oturumu
        /// kavramı olmadığından (REST-220) uygulanmıyor.
        /// </summary>
        Task<BusinessDayDto> CloseAsync();

        Task<BranchDaySettingsDto> GetSettingsAsync();

        Task<BranchDaySettingsDto> UpdateSettingsAsync(UpdateBranchDaySettingsDto input);
    }
}
