using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.Shared.Security;
using Shouldly;
using Volo.Abp.Security.Claims;
using Volo.Abp.Uow;
using Xunit;

namespace Restaurant.Shared.Tests.DomainServices;

/// <summary>
/// bkz. REST-231 - dinamik claim contributor'ının "kilitliyse claim ekler, değilse kaldırır"
/// davranışı. Gerçek HTTP pipeline'ı (AbpDynamicClaimsMiddleware) burada YOK - contributor'ın
/// kendisi doğrudan çağrılıyor; bu, WebModule.cs'teki DynamicContributors kaydının ayrı bir
/// (derleme zamanı) endişe olduğunu, burada test EDİLMEDİĞİNİ göz önünde bulundurur.
/// </summary>
public class SessionLockDynamicClaimsContributor_Tests : SharedIntegrationTestBase
{
    private readonly UserSessionLockManager _sessionLockManager;

    public SessionLockDynamicClaimsContributor_Tests()
    {
        _sessionLockManager = GetRequiredService<UserSessionLockManager>();
    }

    private static ClaimsPrincipal CreatePrincipal(Guid userId)
    {
        var identity = new ClaimsIdentity();
        identity.AddClaim(new Claim(AbpClaimTypes.UserId, userId.ToString()));
        return new ClaimsPrincipal(identity);
    }

    [Fact]
    public async Task ContributeAsync_Should_Add_The_Claim_When_Locked()
    {
        var userId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _sessionLockManager.LockAsync(userId);
        });

        using (var scope = ServiceProvider.CreateScope())
        {
            var uowManager = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>();
            using var uow = uowManager.Begin();

            var contributor = new SessionLockDynamicClaimsContributor();
            var principal = CreatePrincipal(userId);
            var context = new AbpClaimsPrincipalContributorContext(principal, scope.ServiceProvider);

            await contributor.ContributeAsync(context);

            context.ClaimsPrincipal.Identities.First()
                .HasClaim(SessionLockClaimTypes.SessionLocked, SessionLockClaimTypes.TrueValue)
                .ShouldBeTrue();

            await uow.CompleteAsync();
        }
    }

    [Fact]
    public async Task ContributeAsync_Should_Not_Add_The_Claim_When_Not_Locked()
    {
        var userId = Guid.NewGuid();

        using (var scope = ServiceProvider.CreateScope())
        {
            var uowManager = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>();
            using var uow = uowManager.Begin();

            var contributor = new SessionLockDynamicClaimsContributor();
            var principal = CreatePrincipal(userId);
            var context = new AbpClaimsPrincipalContributorContext(principal, scope.ServiceProvider);

            await contributor.ContributeAsync(context);

            context.ClaimsPrincipal.Identities.First()
                .HasClaim(c => c.Type == SessionLockClaimTypes.SessionLocked)
                .ShouldBeFalse();

            await uow.CompleteAsync();
        }
    }
}
