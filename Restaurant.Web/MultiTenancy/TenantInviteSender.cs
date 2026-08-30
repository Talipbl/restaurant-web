using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Restaurant.Shared.MultiTenancy;
using Restaurant.Shared.Onboarding;
using Restaurant.Web.Localization;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Entities;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Emailing;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.TenantManagement;
using Volo.Abp.Uow;

namespace Restaurant.Web.MultiTenancy;

/// <summary>
/// bkz. REST-268 - davet linkinin üretilip admin'e ulaştırılmasının tek yeri.
///
/// Hem kiracı oluşturulduğunda (TenantCreatedInviteHandler) hem de host admin "yeniden gönder"
/// dediğinde (TenantInviteAppService) buradan geçilir; iki ayrı link kurma/e-posta gönderme
/// mantığı olmamalı.
/// </summary>
public class TenantInviteSender : ITransientDependency
{
    private readonly OnboardingTokenManager _onboardingTokenManager;
    private readonly TenantDomainManager _tenantDomainManager;
    private readonly ITenantRepository _tenantRepository;
    private readonly IIdentityUserRepository _identityUserRepository;
    private readonly ICurrentTenant _currentTenant;
    private readonly IEmailSender _emailSender;
    private readonly IConfiguration _configuration;
    private readonly IStringLocalizer<WebResource> _localizer;
    private readonly ILogger<TenantInviteSender> _logger;

    public TenantInviteSender(
        OnboardingTokenManager onboardingTokenManager,
        TenantDomainManager tenantDomainManager,
        ITenantRepository tenantRepository,
        IIdentityUserRepository identityUserRepository,
        ICurrentTenant currentTenant,
        IEmailSender emailSender,
        IConfiguration configuration,
        IStringLocalizer<WebResource> localizer,
        ILogger<TenantInviteSender> logger)
    {
        _onboardingTokenManager = onboardingTokenManager;
        _tenantDomainManager = tenantDomainManager;
        _tenantRepository = tenantRepository;
        _identityUserRepository = identityUserRepository;
        _currentTenant = currentTenant;
        _emailSender = emailSender;
        _configuration = configuration;
        _localizer = localizer;
        _logger = logger;
    }

    /// <summary>
    /// Yeni bir davet üretir ve isteğe bağlı olarak e-postayla gönderir.
    ///
    /// Dönen link ham token içerir - LOGLANMAMALI, yalnızca çağırana (host admin ekranı ya da
    /// e-posta gövdesi) verilmelidir.
    /// </summary>
    /// <param name="sendEmail">
    /// false ise yalnızca link üretilir. "Linki kopyala" akışı e-posta göndermez; SMTP çalışmadığı
    /// durumlarda kiracının kilitlenmemesi için var olan kaçış yolu budur.
    /// </param>
    public virtual async Task<TenantInviteResult> IssueAsync(Guid tenantId, bool sendEmail)
    {
        var tenant = await _tenantRepository.FindAsync(tenantId)
                     ?? throw new EntityNotFoundException(typeof(Tenant), tenantId);

        // Politikayı (tamamlanmış kiracıya yeniden davet yok) domain servisi uygular.
        var invite = await _onboardingTokenManager.IssueForInviteAsync(tenantId);

        var hostname = OnboardingInviteLinkBuilder.ResolveHostname(
            await _tenantDomainManager.GetPrimaryVerifiedHostnameAsync(tenantId),
            tenant.Name,
            _configuration["App:RootDomain"] ?? "localhost");

        var link = OnboardingInviteLinkBuilder.Build(hostname, invite.RawToken);

        var emailSent = false;
        if (sendEmail)
        {
            emailSent = await TrySendEmailAsync(tenant, link, invite.ExpiresAt);
        }

        return new TenantInviteResult(link, invite.ExpiresAt, emailSent);
    }

    /// <summary>
    /// E-posta gönderimi ASLA çağıranı devirmemeli: kiracı oluşturma akışında bir SMTP hatası
    /// kiracının hiç oluşmamasına yol açardı, host admin ekranında ise link zaten üretilmiş
    /// olduğu halde hata görünürdü. Başarısızlık loglanır ve sonuçta bildirilir.
    /// </summary>
    private async Task<bool> TrySendEmailAsync(Tenant tenant, string link, DateTime expiresAt)
    {
        try
        {
            var adminEmail = await FindAdminEmailAsync(tenant.Id);
            if (adminEmail.IsNullOrWhiteSpace())
            {
                _logger.LogWarning(
                    "Kiracı {TenantId} için davet e-postası gönderilemedi: admin kullanıcısının e-posta adresi yok.",
                    tenant.Id);
                return false;
            }

            var displayName = tenant.GetProperty<string>("DisplayName").IsNullOrWhiteSpace()
                ? tenant.Name
                : tenant.GetProperty<string>("DisplayName");

            var subject = _localizer["Onboarding:InviteEmail:Subject", displayName!];
            var body = _localizer[
                "Onboarding:InviteEmail:Body",
                displayName!,
                link,
                expiresAt.ToString("g")];

            await _emailSender.SendAsync(adminEmail!, subject, body, isBodyHtml: false);
            return true;
        }
        catch (Exception exception)
        {
            // Link ve token bilerek loglanmıyor.
            _logger.LogError(
                exception,
                "Kiracı {TenantId} için davet e-postası gönderilemedi. Link host admin panelinden yeniden üretilebilir.",
                tenant.Id);
            return false;
        }
    }

    /// <summary>
    /// Admin kullanıcı kiracının KENDİ verisinde yaşıyor; CurrentTenant değiştirilmeden
    /// sorgulanırsa IMultiTenant filtresi onu gizler ve sonuç daima boş döner.
    /// </summary>
    private async Task<string?> FindAdminEmailAsync(Guid tenantId)
    {
        using (_currentTenant.Change(tenantId))
        {
            var admin = await _identityUserRepository.FindByNormalizedUserNameAsync("ADMIN");
            return admin?.Email;
        }
    }
}

/// <param name="Link">Ham token içerir; loglanmamalıdır.</param>
/// <param name="EmailSent">
/// E-posta gerçekten gönderildi mi. false ise link yine geçerlidir - host admin onu elle
/// iletebilir.
/// </param>
public sealed record TenantInviteResult(string Link, DateTime ExpiresAt, bool EmailSent);
