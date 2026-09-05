using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.Shared;
using Restaurant.Shared.Data;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Security;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;
using Xunit;

namespace Restaurant.BranchBox.Tests;

/// <summary>
/// bkz. REST-297 - kutuda yapılan giriş denemelerinin denetim izi.
///
/// <para>
/// İzin değeri başarısız denemelerde: "kim, ne zaman, hangi kullanıcı adıyla denedi" sorusunun
/// cevabı olmadan bir kutuya yapılan kaba kuvvet denemesi hiç görünmez. Bu yüzden testlerin
/// ağırlığı başarısız yollarda.
/// </para>
/// </summary>
public class BranchBoxLoginAudit_Tests : BranchBoxIntegrationTestBase
{
    private const string ValidPin = "1234";
    private const string LoginPath = "/api/branchbox/account/login";

    [Fact]
    public async Task Successful_Login_Should_Be_Recorded()
    {
        var userName = await CreateUserAsync();

        var response = await Client.PostAsJsonAsync(LoginPath, new { UserName = userName, Pin = ValidPin });
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        var log = await GetLatestLogAsync(userName);

        log.ShouldNotBeNull();
        log!.IsSuccessful.ShouldBeTrue();
        log.FailureCode.ShouldBeNull();
        log.UserId.ShouldNotBeNull();
        log.OrganizationUnitId.ShouldBe(BranchBoxTestData.OrganizationUnitId);
    }

    /// <summary>
    /// Yanlış PIN denemesi, başarısızlık SEBEBİYLE birlikte kaydedilmeli. Sebep yazılmazsa
    /// "yanlış PIN" ile "iptal edilmiş kullanıcı" izde ayırt edilemez ve iki farklı olay tek
    /// görünüme düşer.
    /// </summary>
    [Fact]
    public async Task Failed_Login_Should_Be_Recorded_With_Its_Reason()
    {
        var userName = await CreateUserAsync();

        await Client.PostAsJsonAsync(LoginPath, new { UserName = userName, Pin = "9999" });

        var log = await GetLatestLogAsync(userName);

        log.ShouldNotBeNull();
        log!.IsSuccessful.ShouldBeFalse();
        log.FailureCode.ShouldBe(SharedErrorCodes.BranchBoxLoginFailed);
    }

    /// <summary>
    /// Bilinmeyen kullanıcı adıyla yapılan deneme de kaydedilir; <c>UserId</c> boş kalır.
    /// "Olmayan kullanıcılarla deneniyor" bir saldırı işaretidir ve kaydı atlamak tam da
    /// görülmesi gereken deseni kör ederdi.
    /// </summary>
    [Fact]
    public async Task Unknown_User_Attempt_Should_Be_Recorded_Without_A_UserId()
    {
        await MarkIdentitySyncedAsync();

        var userName = $"yok-{Guid.NewGuid():N}";

        await Client.PostAsJsonAsync(LoginPath, new { UserName = userName, Pin = ValidPin });

        var log = await GetLatestLogAsync(userName);

        log.ShouldNotBeNull();
        log!.IsSuccessful.ShouldBeFalse();
        log.UserId.ShouldBeNull();
        log.UserName.ShouldBe(userName);
    }

    /// <summary>
    /// Denetim kaydı PIN'i HİÇBİR biçimde taşımamalı — ne düz metin ne hash. Sözleşmede böyle
    /// bir alanın bulunmadığı doğrulanıyor; ileride eklenirse bu test düşer.
    /// </summary>
    [Fact]
    public void Audit_Log_Should_Not_Have_Any_Pin_Carrying_Field()
    {
        var propertyNames = typeof(BranchBoxLoginAuditLog)
            .GetProperties()
            .Select(p => p.Name)
            .ToList();

        propertyNames.ShouldNotContain(name => name.Contains("Pin", StringComparison.OrdinalIgnoreCase));
        propertyNames.ShouldNotContain(name => name.Contains("Password", StringComparison.OrdinalIgnoreCase));
        propertyNames.ShouldNotContain(name => name.Contains("Secret", StringComparison.OrdinalIgnoreCase));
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

    private async Task<BranchBoxLoginAuditLog?> GetLatestLogAsync(string userName)
    {
        BranchBoxLoginAuditLog? log = null;

        await InTenantScopeAsync(async provider =>
        {
            var repository = provider.GetRequiredService<IRepository<BranchBoxLoginAuditLog, Guid>>();
            var query = await repository.GetQueryableAsync();

            log = query
                .Where(x => x.UserName == userName)
                .OrderByDescending(x => x.CreationTime)
                .FirstOrDefault();
        });

        return log;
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
