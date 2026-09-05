using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.BranchBox.Security;
using Restaurant.Shared;
using Restaurant.Shared.Data;
using Restaurant.Shared.Security;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;
using Xunit;

namespace Restaurant.BranchBox.Tests;

/// <summary>
/// bkz. REST-297 - kutuda yerel giriş.
///
/// Kabul kriterinin özü: internet olmadan da giriş yapılabilmeli. Test host'u zaten ulaşılamaz
/// bir bulut adresiyle koşuyor (bkz. TestProgram), yani buradaki her başarılı giriş fiilen
/// çevrimdışı bir giriştir.
/// </summary>
public class BranchBoxLogin_Tests : BranchBoxIntegrationTestBase
{
    private const string ValidPin = "1234";
    private const string LoginPath = "/api/branchbox/account/login";

    /* ========================================
     * BAŞARILI GİRİŞ
     * ======================================== */

    [Fact]
    public async Task Should_Sign_In_With_Correct_Pin_And_Issue_Box_Cookie()
    {
        var userName = await CreateUserWithPinAsync(ValidPin);

        var response = await PostLoginAsync(userName, ValidPin);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        // Çerezin ADI kutuya özel olmalı: bulutla aynı ad, aynı tarayıcıda birinin diğerini
        // ezmesi demekti.
        response.Headers.TryGetValues("Set-Cookie", out var cookies).ShouldBeTrue();
        cookies!.ShouldContain(c => c.StartsWith(".Restaurant.BranchBox.Identity"));
    }

    /* ========================================
     * BAŞARISIZ GİRİŞ
     * ======================================== */

    /// <summary>
    /// Yanlış PIN sayacı artırmalı; artırmasaydı deneme sınırı hiç dolmaz ve PIN sınırsız
    /// denenebilirdi.
    /// </summary>
    [Fact]
    public async Task Wrong_Pin_Should_Fail_And_Increment_Failed_Attempts()
    {
        var userName = await CreateUserWithPinAsync(ValidPin);
        var userId = await GetUserIdAsync(userName);

        var response = await PostLoginAsync(userName, "9999");

        response.IsSuccessStatusCode.ShouldBeFalse();

        await InTenantScopeAsync(async provider =>
        {
            var pinManager = provider.GetRequiredService<UserPinManager>();
            (await pinManager.GetFailedAttemptCountAsync(userId)).ShouldBe(1);
        });
    }

    /// <summary>
    /// Bilinmeyen kullanıcı ile yanlış PIN AYNI hatayı vermeli; ayrışsaydı kutuya erişebilen
    /// biri "bu kullanıcı var mı" sorusunu deneme yanılmayla cevaplardı.
    /// </summary>
    [Fact]
    public async Task Unknown_User_Should_Fail_Like_A_Wrong_Pin()
    {
        // Kullanıcı yaratılmıyor ama kutunun taze sayılması gerekiyor: çevrimdışı ömür politikası
        // hiç senkron olmamış kutuda girişi zaten reddeder ve bu testin ölçtüğü şeyi gölgelerdi.
        await MarkIdentitySyncedAsync();

        var response = await PostLoginAsync($"yok-{Guid.NewGuid():N}", ValidPin);

        response.IsSuccessStatusCode.ShouldBeFalse();
        (await response.Content.ReadAsStringAsync())
            .ShouldContain(SharedErrorCodes.BranchBoxLoginFailed);
    }

    /// <summary>
    /// İptal edilen kullanıcı kutuda oturum AÇAMAZ. Kimlik senkronu iptali kullanıcıyı
    /// pasifleştirerek taşıyor (bkz. REST-297 → kimlik kanalı); burada o pasifliğin fiilen
    /// girişi kapattığı doğrulanıyor.
    /// </summary>
    [Fact]
    public async Task Deactivated_User_Should_Not_Be_Able_To_Sign_In()
    {
        var userName = await CreateUserWithPinAsync(ValidPin);
        var userId = await GetUserIdAsync(userName);

        await InTenantScopeAsync(async provider =>
        {
            var repository = provider.GetRequiredService<IRepository<IdentityUser, Guid>>();
            var user = await repository.GetAsync(userId);
            user.SetIsActive(false);
            await repository.UpdateAsync(user);
        });

        var response = await PostLoginAsync(userName, ValidPin);

        response.IsSuccessStatusCode.ShouldBeFalse();
        (await response.Content.ReadAsStringAsync())
            .ShouldContain(SharedErrorCodes.BranchBoxLoginFailed);
    }

    /// <summary>
    /// PIN'i olmayan kullanıcı AYRI bir hata alır: kasiyerin yapabileceği bir şey yok, PIN
    /// merkezde tanımlanıyor. Genel hataya katılsaydı kasiyer yanlış PIN girdiğini sanıp
    /// denemeye devam ederdi.
    /// </summary>
    [Fact]
    public async Task User_Without_Pin_Should_Get_A_Distinct_Error()
    {
        var userName = await CreateUserAsync();

        var response = await PostLoginAsync(userName, ValidPin);

        response.IsSuccessStatusCode.ShouldBeFalse();
        (await response.Content.ReadAsStringAsync())
            .ShouldContain(SharedErrorCodes.BranchBoxLoginPinNotSet);
    }

    /// <summary>
    /// Sınır dolduktan sonra DOĞRU PIN de kabul edilmemeli; edilseydi sınırın caydırıcılığı
    /// kalmazdı. Varsayılan sınır 5 (bkz. SharedSettingDefinitionProvider).
    /// </summary>
    [Fact]
    public async Task Exceeding_Attempt_Limit_Should_Block_Even_The_Correct_Pin()
    {
        var userName = await CreateUserWithPinAsync(ValidPin);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            await PostLoginAsync(userName, "9999");
        }

        var response = await PostLoginAsync(userName, ValidPin);

        response.IsSuccessStatusCode.ShouldBeFalse();
        (await response.Content.ReadAsStringAsync())
            .ShouldContain(SharedErrorCodes.BranchBoxLoginPinAttemptsExceeded);
    }

    /* ========================================
     * KURULUM YARDIMCILARI
     * ======================================== */

    private Task<HttpResponseMessage> PostLoginAsync(string userName, string pin)
    {
        return Client.PostAsJsonAsync(LoginPath, new { UserName = userName, Pin = pin });
    }

    private async Task<string> CreateUserAsync()
    {
        // Çevrimdışı oturum ömrü politikası hiç senkron olmamış kutuda girişi reddediyor
        // (bkz. REST-297 → P4); testin ilgilendiği şey o değil, kutuyu taze sayıyoruz.
        await MarkIdentitySyncedAsync();

        var userName = $"kasiyer-{Guid.NewGuid():N}";

        await InTenantScopeAsync(async provider =>
        {
            var repository = provider.GetRequiredService<IRepository<IdentityUser, Guid>>();

            // NormalizedUserName'i ctor dolduruyor; giriş araması da o alan üzerinden yapılıyor.
            var user = new IdentityUser(
                Guid.NewGuid(),
                userName,
                $"{userName}@test.local",
                BranchBoxTestData.TenantId);

            user.AddOrganizationUnit(BranchBoxTestData.OrganizationUnitId);

            await repository.InsertAsync(user);
        });

        return userName;
    }

    private async Task<string> CreateUserWithPinAsync(string pin)
    {
        var userName = await CreateUserAsync();
        var userId = await GetUserIdAsync(userName);

        await InTenantScopeAsync(async provider =>
        {
            var pinManager = provider.GetRequiredService<UserPinManager>();
            await pinManager.SetInitialPinAsync(userId, pin);
        });

        return userName;
    }

    private async Task<Guid> GetUserIdAsync(string userName)
    {
        var id = Guid.Empty;

        await InTenantScopeAsync(async provider =>
        {
            var repository = provider.GetRequiredService<IRepository<IdentityUser, Guid>>();
            var query = await repository.GetQueryableAsync();

            id = query.First(u => u.UserName == userName).Id;
        });

        return id;
    }

    /// <summary>
    /// Kutunun kiracı/şube bağlamında koşar. İstek yolunda bunu <c>SiteScopeMiddleware</c>
    /// kuruyor; test verisini onun DIŞINDA kurduğumuz için burada elle kurulmalı, yoksa
    /// kullanıcı kiracısız yazılır ve giriş sırasında hiç bulunamaz.
    /// </summary>
    private async Task InTenantScopeAsync(Func<IServiceProvider, Task> action)
    {
        using var scope = ServiceProvider.CreateScope();
        var provider = scope.ServiceProvider;

        var currentTenant = provider.GetRequiredService<ICurrentTenant>();
        var currentOu = provider.GetRequiredService<ICurrentOrganizationUnit>();
        var uowManager = provider.GetRequiredService<Volo.Abp.Uow.IUnitOfWorkManager>();

        using (currentTenant.Change(BranchBoxTestData.TenantId))
        {
            currentOu.Change(BranchBoxTestData.OrganizationUnitId);

            using var uow = uowManager.Begin(requiresNew: true);
            await action(provider);
            await uow.CompleteAsync();
        }
    }
}
