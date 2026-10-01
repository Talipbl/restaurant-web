using Restaurant.Sync.Dtos;
using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Restaurant.Sync.Services
{
    /// <summary>
    /// Host'un, kiracının verdiği geçiş onayını salt-okunur olarak incelemesini sağlar.
    /// Onay verme ve geri alma işlemleri kiracı yüzeyinde kalır.
    /// </summary>
    public interface IHostCutoverAuthorizationAppService : IApplicationService
    {
        /// <summary>Kutunun açık onayı; yoksa null.</summary>
        Task<CutoverAuthorizationDto?> GetOpenForBoxAsync(Guid boxId);
    }
}
