using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Restaurant.Web.MultiTenancy;
using Restaurant.Web.Permissions;
using Restaurant.Web.Services.Dtos;
using Volo.Abp;

namespace Restaurant.Web.Services;

/// <summary>
/// bkz. REST-268 - host admin'in davet linki yönetimi (FED-176 bu uçları kullanır).
///
/// TenantQuotaUsageAppService İLE AYNI desen: host-only bir yönetim yüzeyi olduğundan
/// IsMetadataEnabled=false ile Swagger'dan gizlenir. Bu dokümantasyon hijyeni; asıl koruma
/// WebPermissions.Tenants.ManageInvite iznindedir ve o izin MultiTenancySides.Host ile tanımlı
/// olduğu için hiçbir kiracıya verilemez.
///
/// İki metot da YENİ token üretir; "mevcut linki oku" diye bir işlem yoktur çünkü ham token
/// hiçbir yerde saklanmaz.
/// </summary>
[RemoteService(IsMetadataEnabled = false)]
[Authorize(WebPermissions.Tenants.ManageInvite)]
public class TenantInviteAppService : WebAppService, ITenantInviteAppService
{
    private readonly TenantInviteSender _tenantInviteSender;

    public TenantInviteAppService(TenantInviteSender tenantInviteSender)
    {
        _tenantInviteSender = tenantInviteSender;
    }

    public async Task<TenantInviteLinkDto> ResendInviteAsync(Guid tenantId)
    {
        return MapToDto(await _tenantInviteSender.IssueAsync(tenantId, sendEmail: true));
    }

    public async Task<TenantInviteLinkDto> RegenerateInviteLinkAsync(Guid tenantId)
    {
        return MapToDto(await _tenantInviteSender.IssueAsync(tenantId, sendEmail: false));
    }

    private static TenantInviteLinkDto MapToDto(TenantInviteResult result) => new()
    {
        Link = result.Link,
        ExpiresAt = result.ExpiresAt,
        EmailSent = result.EmailSent
    };
}
