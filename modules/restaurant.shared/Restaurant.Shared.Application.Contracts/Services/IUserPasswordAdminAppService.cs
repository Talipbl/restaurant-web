using System;
using System.Threading.Tasks;
using Restaurant.Shared.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Shared.Security
{
    /// <summary>
    /// Kullanıcı parolası yönetimi için uygulama servisi arayüzü. Bu servis, kullanıcı parolalarını sıfırlamak için gerekli yetkilendirme ve iş mantığını sağlar.
    /// </summary>
    public interface IUserPasswordAdminAppService : IApplicationService
    {
        Task ResetPasswordAsync(Guid userId, ResetUserPasswordDto input);
    }
}
