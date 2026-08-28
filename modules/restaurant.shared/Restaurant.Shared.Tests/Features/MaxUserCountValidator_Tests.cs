using System;
using System.Threading.Tasks;
using Restaurant.Shared.Features;
using Restaurant.Shared.Tests.Fakes;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Features;
using Volo.Abp.Identity;
using Xunit;

namespace Restaurant.Shared.Tests.Features;

/// <summary>bkz. MaxUserCountValidator sınıf üstü açıklaması - burada BİLİNÇLİ olarak
/// IIdentityUserRepository.InsertAsync (bu projedeki DİĞER testlerin CreateTestUserAsync helper'ının
/// KULLANDIĞI, UserManager'ı ATLAYAN kısayol) DEĞİL, doğrudan IdentityUserManager.CreateAsync
/// kullanılır - asıl doğrulanan şey, ABP'nin KENDİ UserManager&lt;TUser&gt;.CreateAsync akışının bu
/// validator'ı GERÇEKTEN çalıştırdığıdır (bkz. sınıf üstü açıklaması - IdentityUserAppService.CreateAsync
/// de AYNI akışı kullanır, test edilmeyen dolaylı bir varsayım OLMAKTAN çıkar).</summary>
public class MaxUserCountValidator_Tests : SharedIntegrationTestBase
{
    private readonly IdentityUserManager _userManager;
    private readonly IIdentityUserRepository _userRepository;
    private readonly FakeFeatureChecker _featureChecker;

    public MaxUserCountValidator_Tests()
    {
        _userManager = GetRequiredService<IdentityUserManager>();
        _userRepository = GetRequiredService<IIdentityUserRepository>();
        _featureChecker = (FakeFeatureChecker)GetRequiredService<IFeatureChecker>();
    }

    [Fact]
    public async Task CreateAsync_Should_Fail_When_MaxUsers_Reached()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var baselineCount = await _userRepository.GetCountAsync();
            _featureChecker.SetQuota(QuotaFeatures.MaxUsers, (int)baselineCount + 1);
            try
            {
                var first = new IdentityUser(Guid.NewGuid(), "quota-user-1", "quota-user-1@test.local");
                var firstResult = await _userManager.CreateAsync(first, "Str0ngP@ssword!");
                firstResult.Succeeded.ShouldBeTrue();

                var second = new IdentityUser(Guid.NewGuid(), "quota-user-2", "quota-user-2@test.local");
                var secondResult = await _userManager.CreateAsync(second, "Str0ngP@ssword!");

                secondResult.Succeeded.ShouldBeFalse();
                secondResult.Errors.ShouldContain(e => e.Code == SharedErrorCodes.QuotaExceeded);

                // bkz. REST-265 kabul kriteri "mevcut kayıtlar etkilenmiyor" - ilk kullanıcı reddedilen
                // ikinci denemeden SONRA da hâlâ okunabilir olmalı.
                var stillThere = await _userRepository.FindAsync(first.Id);
                stillThere.ShouldNotBeNull();
            }
            finally
            {
                _featureChecker.SetQuota(QuotaFeatures.MaxUsers, QuotaFeatures.Unlimited);
            }
        });
    }

    /// <summary>bkz. sınıf üstü açıklaması "ValidateAsync GÜNCELLEME akışında da çalışır" - kota
    /// dolduktan SONRA mevcut bir kullanıcıyı güncellemek YİNE DE başarılı olmalı.</summary>
    [Fact]
    public async Task UpdateAsync_Should_Succeed_Even_When_MaxUsers_Reached()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var user = new IdentityUser(Guid.NewGuid(), "quota-update-user", "quota-update-user@test.local");
            (await _userManager.CreateAsync(user, "Str0ngP@ssword!")).Succeeded.ShouldBeTrue();

            var currentCount = await _userRepository.GetCountAsync();
            _featureChecker.SetQuota(QuotaFeatures.MaxUsers, (int)currentCount);
            try
            {
                var updateResult = await _userManager.SetUserNameAsync(user, "quota-update-user-renamed");

                updateResult.Succeeded.ShouldBeTrue();
            }
            finally
            {
                _featureChecker.SetQuota(QuotaFeatures.MaxUsers, QuotaFeatures.Unlimited);
            }
        });
    }
}
