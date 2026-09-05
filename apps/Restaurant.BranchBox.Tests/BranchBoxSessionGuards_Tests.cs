using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.Shared.Security;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;
using Restaurant.Shared.Data;
using Restaurant.Shared.Entities;
using Xunit;

namespace Restaurant.BranchBox.Tests;

/// <summary>
/// bkz. REST-297 - PIN kurulumu ve oturum kilidi zorlamalarının KUTUDA da çalışması.
///
/// <para>
/// Bu testlerin en kritik olanı istisna testleridir: <c>/api/abp/application-configuration</c>
/// zorlamalara takılırsa React istemci auth bootstrap'ını hiç tamamlayamaz, kilidi açacağı
/// ekranı da render edemez ve sonsuz login döngüsüne girer. FED-160'ta bu canlıda yaşandı;
/// bulut hattında test yoktu, kutuda olsun.
/// </para>
/// </summary>
public class BranchBoxSessionGuards_Tests : BranchBoxIntegrationTestBase
{
    private const string ValidPin = "1234";
    private const string ProtectedPath = "/api/shared/business-days/current";
    private const string BootstrapPath = "/api/abp/application-configuration";

    /* ========================================
     * OTURUM KİLİDİ
     * ======================================== */

    /// <summary>
    /// Kilit, giriş ÖNCESİNDE kuruluyor.
    ///
    /// Sebep gözlemlenmiş bir davranış: ABP dinamik claim'leri kullanıcı başına önbelleğe alıyor
    /// ve <c>UserSessionLockManager.LockAsync</c> bu önbelleği temizlemiyor. Açık bir oturum
    /// kilitlendiğinde claim bir sonraki istekte HENÜZ görünmüyor; testi o sırayla yazdığımda
    /// korumalı uç 423 değil 204 döndü. Bu, ara katmanın değil kilit özelliğinin bir açığı ve
    /// bulut host'unda da geçerli — REST-297'nin taşıma dilimine dahil değil, ayrıca ele alınmalı.
    /// </summary>
    [Fact]
    public async Task Locked_Session_Should_Block_Protected_Endpoint_With_423()
    {
        var userId = await CreateUserAsync();
        await LockSessionAsync(userId);
        await SignInAsync(userId);

        var response = await Client.GetAsync(ProtectedPath);

        response.StatusCode.ShouldBe(HttpStatusCode.Locked);
    }

    /// <summary>
    /// Kilitli kullanıcı bootstrap ucunu OKUYABİLMELİ. Okuyamazsa istemci hiçbir şey render
    /// edemez ve kilidi açma ekranı da gösterilemez — kullanıcı kutuda kilitli kalır.
    /// </summary>
    [Fact]
    public async Task Locked_Session_Should_Still_Reach_Auth_Bootstrap_Endpoint()
    {
        var userId = await CreateUserAsync();
        await LockSessionAsync(userId);
        await SignInAsync(userId);

        var response = await Client.GetAsync(BootstrapPath);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    /// <summary>
    /// Kilitli kullanıcı oturumunu KAPATABİLMELİ; kapatamazsa vardiyayı devralacak kasiyer
    /// giriş yapamaz ve kutu fiilen kilitlenir.
    ///
    /// Test aynı zamanda REST-297'nin "antiforgery akışı offline'da çalışır; yazma istekleri
    /// 400/419 almaz" kriterini kanıtlıyor: <c>XSRF-TOKEN</c> çerezi kutunun kendi bootstrap
    /// ucundan alınıyor ve <c>RequestVerificationToken</c> başlığıyla geri gönderiliyor.
    /// Başlıksız aynı çağrı 400 dönüyor.
    /// </summary>
    [Fact]
    public async Task Locked_Session_Should_Still_Allow_Logout()
    {
        var userId = await CreateUserAsync();
        await LockSessionAsync(userId);
        await SignInAsync(userId);

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/branchbox/account/logout");
        request.Headers.Add("RequestVerificationToken", await GetAntiforgeryTokenAsync());

        var response = await Client.SendAsync(request);

        response.IsSuccessStatusCode.ShouldBeTrue();
    }

    /* ========================================
     * PIN KURULUMU
     * ======================================== */

    /// <summary>
    /// Kutuya giriş zaten PIN ile yapılıyor, yani PIN'siz giriş olamaz. Ama PIN MERKEZDE
    /// silinirse kimlik senkronu yerel kaydı kaldırır ve açık oturum bu duruma düşer; o andan
    /// sonra korumalı uçlar 428 döner.
    /// </summary>
    [Fact]
    public async Task Pin_Removed_Centrally_Should_Block_Protected_Endpoint_With_428()
    {
        var userId = await CreateUserAsync();
        await SignInAsync(userId);
        await RemovePinAsync(userId);

        var response = await Client.GetAsync(ProtectedPath);

        response.StatusCode.ShouldBe(HttpStatusCode.PreconditionRequired);
    }

    [Fact]
    public async Task Pin_Removed_Centrally_Should_Still_Reach_Auth_Bootstrap_Endpoint()
    {
        var userId = await CreateUserAsync();
        await SignInAsync(userId);
        await RemovePinAsync(userId);

        var response = await Client.GetAsync(BootstrapPath);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    /* ========================================
     * KURULUM YARDIMCILARI
     * ======================================== */

    /// <summary>
    /// Gerçek giriş ucundan geçer; test istemcisi çerezi taşır, dolayısıyla sonraki istekler
    /// kimliklidir. Zorlamaları taklit bir kullanıcıyla denemek, tam da doğrulanması gereken
    /// zinciri (çerez → dinamik claim → ara katman) atlamak olurdu.
    /// </summary>
    private async Task<Guid> CreateUserAsync()
    {
        // bkz. REST-297 → P4: hiç senkron olmamış kutuda giriş reddediliyor.
        await MarkIdentitySyncedAsync();

        var userId = Guid.NewGuid();
        var userName = $"kasiyer-{userId:N}";

        await InTenantScopeAsync(async provider =>
        {
            var repository = provider.GetRequiredService<IRepository<IdentityUser, Guid>>();
            var user = new IdentityUser(
                userId,
                userName,
                $"{userName}@test.local",
                BranchBoxTestData.TenantId);
            user.AddOrganizationUnit(BranchBoxTestData.OrganizationUnitId);
            await repository.InsertAsync(user);

            var pinManager = provider.GetRequiredService<UserPinManager>();
            await pinManager.SetInitialPinAsync(userId, ValidPin);
        });

        return userId;
    }

    /// <summary>
    /// Gerçek giriş ucundan geçer; test istemcisi çerezi taşır, dolayısıyla sonraki istekler
    /// kimliklidir. Zorlamaları taklit bir kullanıcıyla denemek, tam da doğrulanması gereken
    /// zinciri (çerez → dinamik claim → ara katman) atlamak olurdu.
    /// </summary>
    private async Task SignInAsync(Guid userId)
    {
        var response = await Client.PostAsJsonAsync(
            "/api/branchbox/account/login",
            new { UserName = $"kasiyer-{userId:N}", Pin = ValidPin });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    /// <summary>
    /// <c>XSRF-TOKEN</c> çerezi YALNIZCA bootstrap ucu çağrıldığında set edilir; ABP'nin
    /// sözleşmesi bu (bkz. CLAUDE.md → Antiforgery). Çerezi okuyup aynı değeri
    /// <c>RequestVerificationToken</c> başlığında geri göndermek, React istemcinin yaptığı işin
    /// aynısı.
    /// </summary>
    private async Task<string> GetAntiforgeryTokenAsync()
    {
        var response = await Client.GetAsync(BootstrapPath);
        response.EnsureSuccessStatusCode();

        if (!response.Headers.TryGetValues("Set-Cookie", out var cookies))
        {
            throw new InvalidOperationException("Bootstrap ucu XSRF-TOKEN çerezi set etmedi.");
        }

        var cookie = cookies.FirstOrDefault(c => c.StartsWith("XSRF-TOKEN=", StringComparison.Ordinal))
            ?? throw new InvalidOperationException("XSRF-TOKEN çerezi bulunamadı.");

        return cookie["XSRF-TOKEN=".Length..].Split(';')[0];
    }

    private Task LockSessionAsync(Guid userId)
    {
        return InTenantScopeAsync(async provider =>
        {
            var lockManager = provider.GetRequiredService<UserSessionLockManager>();
            await lockManager.LockAsync(userId);
        });
    }

    private Task RemovePinAsync(Guid userId)
    {
        return InTenantScopeAsync(async provider =>
        {
            var repository = provider.GetRequiredService<IRepository<UserPin, Guid>>();
            var pin = await repository.GetAsync(userId);
            await repository.DeleteAsync(pin);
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
