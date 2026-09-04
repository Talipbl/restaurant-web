using Restaurant.Shared.Dtos;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Services;
using Shouldly;
using System;
using System.Threading.Tasks;
using Xunit;

namespace Restaurant.Shared.Tests.ApplicationServices;

/// <summary>
/// bkz. REST-281 - kutu kayıt defterinin uygulama katmanı. Ağırlık, kutunun kendi çağırdığı
/// uç noktalarda: provizyon ve heartbeat.
/// </summary>
public class SiteControllerBoxAppService_Tests : SharedIntegrationTestBase
{
    private readonly ISiteControllerBoxAppService _appService;

    public SiteControllerBoxAppService_Tests()
    {
        _appService = GetRequiredService<ISiteControllerBoxAppService>();
    }

    [Fact]
    public async Task Create_Should_Return_Box_As_Pending_And_Offline()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var box = await CreateBoxAsync();

            box.Status.ShouldBe(SiteControllerBoxStatus.Pending);
            box.IsOnline.ShouldBeFalse();
            box.LastSeenAt.ShouldBeNull();
        });
    }

    /// <summary>Provizyon: kutu token'ı verir, kalıcı sırrı alır ve heartbeat gönderebilir hâle gelir.</summary>
    [Fact]
    public async Task Enroll_Then_Heartbeat_Should_Bring_Box_Online()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var box = await CreateBoxAsync();
            var token = await _appService.IssueEnrollmentTokenAsync(box.Id);

            var enrolled = await _appService.EnrollAsync(new EnrollSiteControllerBoxDto
            {
                BoxId = box.Id,
                EnrollmentToken = token.Secret
            });

            var result = await _appService.HeartbeatAsync(new SiteControllerHeartbeatDto
            {
                BoxId = box.Id,
                Credential = enrolled.Secret,
                Version = "1.0.0",
                OperatingSystem = "Windows 11",
                QueueDepth = 3,
                TerminalCount = 2
            });

            result.Accepted.ShouldBeTrue();
            result.IsRevoked.ShouldBeFalse();

            var reloaded = await _appService.GetAsync(box.Id);
            reloaded.Status.ShouldBe(SiteControllerBoxStatus.Active);
            reloaded.IsOnline.ShouldBeTrue();
            reloaded.LastQueueDepth.ShouldBe(3);
            reloaded.ReportedVersion.ShouldBe("1.0.0");
        });
    }

    /// <summary>Yanlış sırla gelen heartbeat kabul edilmez ve kutunun durumunu değiştirmez.</summary>
    [Fact]
    public async Task Heartbeat_With_Wrong_Credential_Should_Not_Be_Accepted()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var box = await CreateBoxAsync();
            var token = await _appService.IssueEnrollmentTokenAsync(box.Id);
            await _appService.EnrollAsync(new EnrollSiteControllerBoxDto
            {
                BoxId = box.Id,
                EnrollmentToken = token.Secret
            });

            var result = await _appService.HeartbeatAsync(new SiteControllerHeartbeatDto
            {
                BoxId = box.Id,
                Credential = "yanlis-sir",
                QueueDepth = 9
            });

            result.Accepted.ShouldBeFalse();
            result.IsRevoked.ShouldBeFalse();

            var reloaded = await _appService.GetAsync(box.Id);
            reloaded.LastQueueDepth.ShouldBe(0);
            reloaded.IsOnline.ShouldBeFalse();
        });
    }

    /// <summary>
    /// İptal edilmiş kutuya bu durum AÇIKÇA bildirilir: kutu "ulaşamıyorum" ile "tanınmıyorum"
    /// durumlarını ayırt edip vardiya sonunda kilitlenebilmeli (bkz. ADR.md → revoke).
    /// </summary>
    [Fact]
    public async Task Heartbeat_Of_Revoked_Box_Should_Report_Revoked()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var box = await CreateBoxAsync();
            var token = await _appService.IssueEnrollmentTokenAsync(box.Id);
            var enrolled = await _appService.EnrollAsync(new EnrollSiteControllerBoxDto
            {
                BoxId = box.Id,
                EnrollmentToken = token.Secret
            });

            await _appService.RevokeAsync(box.Id, new RevokeSiteControllerBoxDto { Reason = "kutu çalındı" });

            var result = await _appService.HeartbeatAsync(new SiteControllerHeartbeatDto
            {
                BoxId = box.Id,
                Credential = enrolled.Secret
            });

            result.Accepted.ShouldBeFalse();
            result.IsRevoked.ShouldBeTrue();
        });
    }

    /// <summary>Bilinmeyen kutu için "iptal edildi" DENMEZ - var olmayan bir kaydın durumu sızdırılmamalı.</summary>
    [Fact]
    public async Task Heartbeat_Of_Unknown_Box_Should_Not_Claim_Revocation()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var result = await _appService.HeartbeatAsync(new SiteControllerHeartbeatDto
            {
                BoxId = Guid.NewGuid(),
                Credential = "herhangi"
            });

            result.Accepted.ShouldBeFalse();
            result.IsRevoked.ShouldBeFalse();
        });
    }

    [Fact]
    public async Task GetList_Should_Return_Boxes_Across_Branches()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            await CreateBoxAsync("Kadıköy");
            await CreateBoxAsync("Beşiktaş");

            var list = await _appService.GetListAsync();

            list.Count.ShouldBeGreaterThanOrEqualTo(2);
        });
    }

    private Task<SiteControllerBoxDto> CreateBoxAsync(string name = "Test Kutusu")
    {
        return _appService.CreateAsync(new CreateSiteControllerBoxDto
        {
            OrganizationUnitId = Guid.NewGuid(),
            Name = name
        });
    }
}
