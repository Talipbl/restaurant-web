using System.Threading.Tasks;
using Restaurant.Shared.Dtos;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Shared.Security
{
    /// <summary>
    /// bkz. REST-234 - kilitleme/açma/başarısız PIN denemesi denetim kaydı. "Açık kimin
    /// vardiyasında çıktı" (REST-220) ve başarısız deneme kümelenmesi (güvenlik sinyali)
    /// sorularını cevaplar. Yalnızca SessionLock.ViewAuditLog izniyle erişilir.
    /// </summary>
    public interface ISessionLockAuditLogAppService : IApplicationService
    {
        Task<PagedResultDto<SessionLockAuditLogDto>> GetListAsync(GetSessionLockAuditLogListInput input);
    }
}
