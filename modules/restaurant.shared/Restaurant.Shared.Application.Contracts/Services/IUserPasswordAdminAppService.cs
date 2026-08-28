using System;
using System.Threading.Tasks;
using Restaurant.Shared.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Shared.Security
{
    /// <summary>
    /// Yöneticinin BAŞKA bir kullanıcının parolasını sıfırlaması. Kullanıcının KENDİ parolasını
    /// değiştirmesi bu arayüzde YOKTUR - o akış ABP'nin hazır
    /// <c>POST /api/account/my-profile/change-password</c> ucudur (mevcut parola doğrulaması orada).
    ///
    /// ABP'nin <c>PUT /api/identity/users/{id}</c> ucu yerine ayrı bir uç olmasının nedeni: o uç
    /// tüm kullanıcı DTO'sunu (roller + ConcurrencyStamp dahil) ister ve şube (OU) kapsamı
    /// tanımaz - bir şube müdürü kiracıdaki HER kullanıcının parolasını sıfırlayabilirdi.
    /// </summary>
    public interface IUserPasswordAdminAppService : IApplicationService
    {
        Task ResetPasswordAsync(Guid userId, ResetUserPasswordDto input);
    }
}
