using System;
using System.Linq;
using System.Threading.Tasks;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Security;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Xunit;

namespace Restaurant.Shared.Tests.DomainServices;

/// <summary>
/// Yönetici tarafından parola sıfırlama ve parola olaylarının denetim kaydı.
/// MaxUserCountValidator_Tests İLE AYNI gerekçe: kullanıcılar IIdentityUserRepository.InsertAsync
/// kısayoluyla DEĞİL, IdentityUserManager.CreateAsync ile oluşturulur - parola hash'i ve
/// SecurityStamp'in gerçek ASP.NET Core Identity akışından gelmesi testin ön koşuludur.
/// </summary>
public class UserPasswordManager_Tests : SharedIntegrationTestBase
{
    private const string OriginalPassword = "Str0ngP@ssword!";
    private const string NewPassword = "N3wP@ssword!";

    private readonly UserPasswordManager _manager;
    private readonly IdentityUserManager _userManager;
    private readonly IRepository<UserSecurityAuditLog, Guid> _auditLogRepository;

    public UserPasswordManager_Tests()
    {
        _manager = GetRequiredService<UserPasswordManager>();
        _userManager = GetRequiredService<IdentityUserManager>();
        _auditLogRepository = GetRequiredService<IRepository<UserSecurityAuditLog, Guid>>();
    }

    private async Task<IdentityUser> CreateUserAsync(string prefix)
    {
        var user = new IdentityUser(Guid.NewGuid(), $"{prefix}-{Guid.NewGuid():N}", $"{prefix}@test.local");
        (await _userManager.CreateAsync(user, OriginalPassword)).Succeeded.ShouldBeTrue();
        return user;
    }

    [Fact]
    public async Task ResetPasswordAsync_Should_Replace_The_Password_Without_Knowing_The_Old_One()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var target = await CreateUserAsync("pwd-target");
            var actorId = Guid.NewGuid();

            await _manager.ResetPasswordAsync(target.Id, NewPassword, actorId);

            var reloaded = await _userManager.GetByIdAsync(target.Id);

            (await _userManager.CheckPasswordAsync(reloaded, NewPassword)).ShouldBeTrue();
            (await _userManager.CheckPasswordAsync(reloaded, OriginalPassword)).ShouldBeFalse();
        });
    }

    /// <summary>
    /// Hedef kullanıcının DİĞER oturumlarının düşmesi buna bağlıdır (dinamik claim'ler açık,
    /// bkz. WebModule.ConfigureAuthentication) - bu yüzden ayrıca doğrulanır.
    /// </summary>
    [Fact]
    public async Task ResetPasswordAsync_Should_Rotate_The_SecurityStamp()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var target = await CreateUserAsync("pwd-stamp");
            var stampBefore = target.SecurityStamp;

            await _manager.ResetPasswordAsync(target.Id, NewPassword, Guid.NewGuid());

            var reloaded = await _userManager.GetByIdAsync(target.Id);
            reloaded.SecurityStamp.ShouldNotBe(stampBefore);
        });
    }

    [Fact]
    public async Task ResetPasswordAsync_Should_Record_LastPasswordChangeTime()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var target = await CreateUserAsync("pwd-lastchange");

            // IdentityUserManager.CreateAsync bu alanı ZATEN doldurur - "null değil" demek testi
            // boşa çıkarırdı; bu yüzden geçmişe çekip sıfırlamanın onu İLERLETTİĞİ doğrulanır.
            var stale = new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);
            target.SetLastPasswordChangeTime(stale);
            (await _userManager.UpdateAsync(target)).Succeeded.ShouldBeTrue();

            await _manager.ResetPasswordAsync(target.Id, NewPassword, Guid.NewGuid());

            var reloaded = await _userManager.GetByIdAsync(target.Id);
            reloaded.LastPasswordChangeTime.ShouldNotBeNull();
            reloaded.LastPasswordChangeTime!.Value.ShouldBeGreaterThan(stale);
        });
    }

    [Fact]
    public async Task ResetPasswordAsync_Should_Write_An_Audit_Log_Separating_Actor_And_Target()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var target = await CreateUserAsync("pwd-audit");
            var actorId = Guid.NewGuid();

            await _manager.ResetPasswordAsync(target.Id, NewPassword, actorId, "10.0.0.7");

            var logs = await _auditLogRepository.GetListAsync(x => x.TargetUserId == target.Id);
            var log = logs.ShouldHaveSingleItem();

            log.ActorUserId.ShouldBe(actorId);
            log.TargetUserId.ShouldBe(target.Id);
            log.EventType.ShouldBe(UserSecurityEventType.PasswordResetByAdmin);
            log.IpAddress.ShouldBe("10.0.0.7");
        });
    }

    /// <summary>
    /// Kendi parolasını bu yoldan değiştirmek, mevcut parola doğrulamasını atlatmak demektir -
    /// ele geçirilmiş bir oturum parolayı sessizce değiştirebilirdi.
    /// </summary>
    [Fact]
    public async Task ResetPasswordAsync_Should_Throw_When_The_Actor_Is_The_Target()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var user = await CreateUserAsync("pwd-self");

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _manager.ResetPasswordAsync(user.Id, NewPassword, user.Id);
            });

            exception.Code.ShouldBe("Shared:UserPassword:CannotResetSelf");
        });
    }

    /// <summary>
    /// Parola politikası ResetPasswordAsync içinde TEKRARLANMAZ - ABP'nin Abp.Identity.Password.*
    /// ayarlarından AddPasswordAsync tarafından uygulanır. Bu test, o zincirin gerçekten kopmadığını
    /// (yani zayıf parolanın sessizce kabul edilmediğini) doğrular.
    /// </summary>
    [Fact]
    public async Task ResetPasswordAsync_Should_Reject_A_Password_That_Violates_The_Policy()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var target = await CreateUserAsync("pwd-weak");

            await Assert.ThrowsAnyAsync<BusinessException>(async () =>
            {
                await _manager.ResetPasswordAsync(target.Id, "a", Guid.NewGuid());
            });
        });
    }

    /// <summary>
    /// Zayıf parola reddedildiğinde kullanıcı PAROLASIZ kalmamalıdır - RemovePassword + AddPassword
    /// çiftinin ilki başarılı olup ikincisi patladığında ortaya çıkabilecek en tehlikeli durum budur.
    /// </summary>
    [Fact]
    public async Task ResetPasswordAsync_Should_Not_Leave_The_User_Without_A_Password_When_Rejected()
    {
        Guid targetId = default;

        await WithUnitOfWorkAsync(async () =>
        {
            var target = await CreateUserAsync("pwd-weak-rollback");
            targetId = target.Id;

            await Assert.ThrowsAnyAsync<BusinessException>(async () =>
            {
                await _manager.ResetPasswordAsync(target.Id, "a", Guid.NewGuid());
            });
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var reloaded = await _userManager.GetByIdAsync(targetId);
            (await _userManager.HasPasswordAsync(reloaded)).ShouldBeTrue();
        });
    }

    [Fact]
    public async Task LogPasswordChangedBySelfAsync_Should_Write_Actor_Equal_To_Target()
    {
        var userId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.LogPasswordChangedBySelfAsync(userId, "10.0.0.9");
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var log = (await _auditLogRepository.GetListAsync(x => x.TargetUserId == userId)).ShouldHaveSingleItem();

            log.ActorUserId.ShouldBe(userId);
            log.EventType.ShouldBe(UserSecurityEventType.PasswordChangedBySelf);
            log.IpAddress.ShouldBe("10.0.0.9");
        });
    }
}
