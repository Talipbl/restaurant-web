using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Restaurant.Web.MultiTenancy;
using Restaurant.Web.Permissions;
using Restaurant.Web.Services.Dtos;
using Volo.Abp;

namespace Restaurant.Web.Services;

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
