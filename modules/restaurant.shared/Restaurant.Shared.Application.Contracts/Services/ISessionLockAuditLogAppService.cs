using System.Threading.Tasks;
using Restaurant.Shared.Dtos;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Shared.Security
{
    /// <summary>
    /// Kullanıcıların oturum kilitleme ve açma işlemleri ile ilgili denetim kayıtlarını sorgulamak için kullanılan uygulama servis arayüzü.
    /// </summary>
    public interface ISessionLockAuditLogAppService : IApplicationService
    {
        Task<PagedResultDto<SessionLockAuditLogDto>> GetListAsync(GetSessionLockAuditLogListInput input);
    }
}
