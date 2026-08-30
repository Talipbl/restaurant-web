using System;
using System.Threading.Tasks;
using Restaurant.Web.Services.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Web.Services;

/// <summary>bkz. REST-268 - host admin'in kiracı davet linki yönetimi.</summary>
public interface ITenantInviteAppService : IApplicationService
{
    /// <summary>Yeni bir davet linki üretir ve admin'e e-postayla gönderir. Önceki link geçersiz olur.</summary>
    Task<TenantInviteLinkDto> ResendInviteAsync(Guid tenantId);

    /// <summary>
    /// Yeni bir davet linki üretip döner, e-posta GÖNDERMEZ. SMTP çalışmadığında kiracının
    /// kilitlenmemesi için kaçış yolu. Önceki link geçersiz olur.
    ///
    /// Adı bilinçli olarak "Get..." DEĞİL: ABP'nin controller convention'ı "Get" önekini GET
    /// fiiline eşliyor, oysa bu metot yeni token üretiyor - yani MUTASYON yapıyor. GET olarak
    /// yayınlansaydı tarayıcı ön-getirmesi ya da bir link ziyareti bile bekleyen daveti sessizce
    /// geçersiz kılabilirdi.
    /// </summary>
    Task<TenantInviteLinkDto> RegenerateInviteLinkAsync(Guid tenantId);
}
