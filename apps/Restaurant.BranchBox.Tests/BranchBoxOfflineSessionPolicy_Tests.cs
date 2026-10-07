using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.Shared;
using Restaurant.Shared.Data;
using Restaurant.Shared.Security;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;
using Volo.Abp.Uow;
using Xunit;

namespace Restaurant.BranchBox.Tests;

/// <summary>
/// bkz. REST-297 - çevrimdışı oturum ömrü ve iptal edilmiş kullanıcı.
///
/// <para>
/// Story'nin iki kabul kriteri burada: "iptal edilen kullanıcı kutuda oturum açamaz" ve
/// "çevrimdışı oturum ömrü dolduğunda kullanıcı açık ve anlaşılır bir mesaj görür". İkisi de
/// çevrimdışı davranışın SINIRINI çiziyor: kutu internet olmadan çalışmaya devam eder, ama
/// sonsuza kadar değil.
/// </para>
/// </summary>
public class BranchBoxOfflineSessionPolicy_Tests : BranchBoxIntegrationTestBase
{
    private const string ValidPin = "1234";
    private const string LoginPath = "/api/branchbox/account/login";
    private const string ProtectedPath = "/api/shared/business-days/current";
    private const string BootstrapPath = "/api/abp/application-configuration";

    /* ========================================
     * ÇEVRİMDIŞI ÖMÜR
     * ======================================== */

    /// <summary>
    /// Ömür dolduğunda YENİ giriş kabul edilmez ve kullanıcı ne olduğunu anlatan bir hata kodu
    /// alır. Sessiz bir "kullanıcı adı veya PIN hatalı" dönseydi kasiyer PIN'ini yanlış
    /// hatırladığını sanıp denemeye devam ederdi.
    /// </summary>
    [Fact]
    public async Task Expired_Offline_Lifetime_Should_Block_New_Login_With_A_Clear_Code()
    {
        var userName = await CreateUserAsync();
        await MarkIdentitySyncedAsync(DateTime.UtcNow.AddDays(-30));

        var response = await Client.PostAsJsonAsync(
            LoginPath,
            new { UserName = userName, Pin = ValidPin });

        response.IsSuccessStatusCode.ShouldBeFalse();
        (await response.Content.ReadAsStringAsync())
            .ShouldContain(SharedErrorCodes.BranchBoxSessionOfflineExpired);
    }

    /// <summary>
    /// Açık oturum da düşer: ömür, giriş anında değil HER İSTEKTE değerlendirilir. Yalnız girişte
    /// bakılsaydı, kesintiden önce giriş yapmış bir kasiyer aylarca açık kalabilirdi.
    /// </summary>
    [Fact]
    public async Task Expired_Offline_Lifetime_Should_Drop_An_Open_Session()
    {
        var userName = await CreateUserAsync();
        await SignInAsync(userName);

        (await Client.GetAsync(ProtectedPath)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await MarkIdentitySyncedAsync(DateTime.UtcNow.AddDays(-30));

        var response = await Client.GetAsync(ProtectedPath);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await response.Content.ReadAsStringAsync())
            .ShouldContain(SharedErrorCodes.BranchBoxSessionOfflineExpired);
    }

    /// <summary>
    /// Süresi dolmuş kutuda bile bootstrap ucu açık kalmalı; kapalı olsaydı istemci mesajı
    /// gösterecek ekranı hiç render edemezdi (auth bootstrap ucu zorlamaya takılmamalı).
    /// </summary>
    [Fact]
    public async Task Expired_Offline_Lifetime_Should_Still_Reach_Auth_Bootstrap_Endpoint()
    {
        var userName = await CreateUserAsync();
        await SignInAsync(userName);
        await MarkIdentitySyncedAsync(DateTime.UtcNow.AddDays(-30));

        (await Client.GetAsync(BootstrapPath)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    /// <summary>
    /// Kesinti ömrün altındaysa hiçbir şey değişmez: kutu internet olmadan satmaya devam eder.
    /// Bu testin kaybı, politikanın çevrimdışı çalışmayı fiilen iptal etmesi olurdu.
    /// </summary>
    [Fact]
    public async Task Offline_Within_The_Lifetime_Should_Keep_Working()
    {
        var userName = await CreateUserAsync();
        await MarkIdentitySyncedAsync(DateTime.UtcNow.AddDays(-2));

        var response = await Client.PostAsJsonAsync(
            LoginPath,
            new { UserName = userName, Pin = ValidPin });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    /* ========================================
     * İPTAL
     * ======================================== */

    /// <summary>
    /// İptal, kimlik senkronuyla kullanıcıyı pasifleştirerek iniyor. AÇIK oturum bir sonraki
    /// istekte düşmeli: ASP.NET'in güvenlik damgası doğrulaması varsayılan 30 dakikada bir
    /// çalışır ve damga değişmediği için pasifleşmeyi zaten göremez — beklenseydi iptal edilen
    /// kasiyer vardiyayı sonuna kadar sürdürürdü.
    /// </summary>
    [Fact]
    public async Task Revoked_User_Should_Lose_An_Open_Session_On_The_Next_Request()
    {
        var userName = await CreateUserAsync();
        var userId = await SignInAsync(userName);

        (await Client.GetAsync(ProtectedPath)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await DeactivateAsync(userId);

        var response = await Client.GetAsync(ProtectedPath);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await response.Content.ReadAsStringAsync())
            .ShouldContain(SharedErrorCodes.BranchBoxSessionUserRevoked);
    }

    /* ========================================
     * KURULUM YARDIMCILARI
     * ======================================== */

    private async Task<string> CreateUserAsync()
    {
        await MarkIdentitySyncedAsync();

        var userName = $"kasiyer-{Guid.NewGuid():N}";

        await InTenantScopeAsync(async provider =>
        {
            var repository = provider.GetRequiredService<IRepository<IdentityUser, Guid>>();
            var user = new IdentityUser(
                Guid.NewGuid(),
                userName,
                $"{userName}@test.local",
                BranchBoxTestData.TenantId);
            user.AddOrganizationUnit(BranchBoxTestData.OrganizationUnitId);
            await repository.InsertAsync(user);

            var pinManager = provider.GetRequiredService<UserPinManager>();
            await pinManager.SetInitialPinAsync(user.Id, ValidPin);
        });

        return userName;
    }

    private async Task<Guid> SignInAsync(string userName)
    {
        var response = await Client.PostAsJsonAsync(
            LoginPath,
            new { UserName = userName, Pin = ValidPin });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        var userId = Guid.Empty;

        await InTenantScopeAsync(async provider =>
        {
            var repository = provider.GetRequiredService<IRepository<IdentityUser, Guid>>();
            var query = await repository.GetQueryableAsync();
            userId = query.First(u => u.UserName == userName).Id;
        });

        return userId;
    }

    private Task DeactivateAsync(Guid userId)
    {
        return InTenantScopeAsync(async provider =>
        {
            var repository = provider.GetRequiredService<IRepository<IdentityUser, Guid>>();
            var user = await repository.GetAsync(userId);
            user.SetIsActive(false);
            await repository.UpdateAsync(user);
        });
    }

    private async Task InTenantScopeAsync(Func<IServiceProvider, Task> action)
    {
        using var scope = ServiceProvider.CreateScope();
        var provider = scope.ServiceProvider;

        var currentTenant = provider.GetRequiredService<ICurrentTenant>();
        var currentOu = provider.GetRequiredService<ICurrentOrganizationUnit>();
        var uowManager = provider.GetRequiredService<IUnitOfWorkManager>();

        using (currentTenant.Change(BranchBoxTestData.TenantId))
        {
            currentOu.Change(BranchBoxTestData.OrganizationUnitId);

            using var uow = uowManager.Begin(requiresNew: true);
            await action(provider);
            await uow.CompleteAsync();
        }
    }
}
