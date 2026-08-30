using System;
using System.Threading.Tasks;
using Restaurant.Web.Services.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Web.Services;

/// <summary>
/// Kiracı davet linkleriyle ilgili servis. Bu servis, kiracı yöneticisinin e-posta adresine davet linki göndermek ve yeni bir davet linki üretmek için kullanılır.
/// </summary>
public interface ITenantInviteAppService : IApplicationService
{
    /// <summary>Yeni bir davet linki üretir ve admin'e e-postayla gönderir. Önceki link geçersiz olur.</summary>
    Task<TenantInviteLinkDto> ResendInviteAsync(Guid tenantId);

    /// <summary>
    /// Yeni bir davet linki üretip döner, e-posta göndermez. SMTP çalışmadığında kiracının
    /// kilitlenmemesi için kaçış yolu. Önceki link geçersiz olur.
    /// </summary>
    Task<TenantInviteLinkDto> RegenerateInviteLinkAsync(Guid tenantId);
}
