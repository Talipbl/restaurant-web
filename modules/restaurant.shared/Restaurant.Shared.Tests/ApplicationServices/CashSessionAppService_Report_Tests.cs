using System;
using System.Linq;
using System.Security.Claims;
using System.Text;
using System.Threading.Tasks;
using Restaurant.Order.Dtos;
using Restaurant.Order.Services;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Organizations;
using Restaurant.Shared.Tests.Fakes;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Security.Claims;
using Xunit;

namespace Restaurant.Shared.Tests.ApplicationServices;

/// <summary>bkz. REST-220 - kasa raporu/kasiyer karşılaştırması/dışa aktarım.</summary>
public class CashSessionAppService_Report_Tests : SharedIntegrationTestBase
{
    private readonly ICashSessionAppService _cashSessionAppService;
    private readonly CashSessionManager _cashSessionManager;
    private readonly IRepository<IdentityUser, Guid> _userRepository;
    private readonly FakeOrderAppService _fakeOrderAppService;
    private readonly ICurrentPrincipalAccessor _principalAccessor;

    public CashSessionAppService_Report_Tests()
    {
        _cashSessionAppService = GetRequiredService<ICashSessionAppService>();
        _cashSessionManager = GetRequiredService<CashSessionManager>();
        _userRepository = GetRequiredService<IRepository<IdentityUser, Guid>>();
        _fakeOrderAppService = (FakeOrderAppService)GetRequiredService<IOrderAppService>();
        _principalAccessor = GetRequiredService<ICurrentPrincipalAccessor>();
    }

    [Fact]
    public async Task GetSessionReportAsync_Should_Return_Only_Closed_Sessions_Within_BusinessDate_Range()
    {
        var ouId = Guid.NewGuid();
        var cashierId = Guid.NewGuid();

        CashSession inRange = null!;
        await WithUnitOfWorkAsync(async () =>
        {
            var user = await CreateTestUserAsync("cashier-report-1");
            cashierId = user.Id;

            // İş günü aralığının İÇİNDE açılmış, kapanmış bir oturum.
            inRange = await _cashSessionManager.OpenSessionAsync(ouId, cashierId, 100m, cashierId, new DateTime(2026, 8, 20, 10, 0, 0, DateTimeKind.Utc));
            await _cashSessionManager.CloseSessionAsync(inRange.Id, 150m, 140m, cashierId, new DateTime(2026, 8, 20, 18, 0, 0, DateTimeKind.Utc));

            // Aralığın DIŞINDA açılmış bir oturum - raporda GÖRÜNMEMELİ.
            var outOfRange = await _cashSessionManager.OpenSessionAsync(ouId, cashierId, 100m, cashierId, new DateTime(2026, 8, 25, 10, 0, 0, DateTimeKind.Utc));
            await _cashSessionManager.CloseSessionAsync(outOfRange.Id, 100m, 100m, cashierId, new DateTime(2026, 8, 25, 18, 0, 0, DateTimeKind.Utc));

            // Aralığın İÇİNDE ama HENÜZ AÇIK bir oturum - mutabakat henüz yok, raporda GÖRÜNMEMELİ.
            await _cashSessionManager.OpenSessionAsync(ouId, cashierId, 100m, Guid.NewGuid(), new DateTime(2026, 8, 21, 10, 0, 0, DateTimeKind.Utc));

            _fakeOrderAppService.SetCashSessionPaymentSummary(inRange.Id, new CashSessionPaymentSummaryDto
            {
                CashAmount = 40m,
                CardAmount = 60m,
                CashTipTotal = 5m
            });
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var result = await _cashSessionAppService.GetSessionReportAsync(new GetCashSessionReportInput
            {
                OrganizationUnitId = ouId,
                FromBusinessDate = new DateOnly(2026, 8, 19),
                ToBusinessDate = new DateOnly(2026, 8, 22)
            });

            result.TotalCount.ShouldBe(1);
            var item = result.Items.Single();
            item.Id.ShouldBe(inRange.Id);
            item.CashierUserId.ShouldBe(cashierId);
            item.CashierDisplayName.ShouldBe("cashier-report-1");
            item.CountedCash.ShouldBe(150m);
            item.ExpectedCash.ShouldBe(140m);
            item.Difference.ShouldBe(10m); // fazla
            item.PaymentBreakdown.CashAmount.ShouldBe(40m);
            item.PaymentBreakdown.CardAmount.ShouldBe(60m);
            item.PaymentBreakdown.CashTipTotal.ShouldBe(5m);
        });
    }

    /// <summary>bkz. REST-220 kuralı - fark İŞARETLİ: eksi = açık.</summary>
    [Fact]
    public async Task GetSessionReportAsync_Should_Report_Negative_Difference_For_Shortfall()
    {
        var ouId = Guid.NewGuid();
        var cashierId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            var session = await _cashSessionManager.OpenSessionAsync(ouId, cashierId, 100m, cashierId, new DateTime(2026, 8, 20, 10, 0, 0, DateTimeKind.Utc));
            await _cashSessionManager.CloseSessionAsync(session.Id, countedCash: 80m, expectedCash: 100m, cashierId, new DateTime(2026, 8, 20, 18, 0, 0, DateTimeKind.Utc));
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var result = await _cashSessionAppService.GetSessionReportAsync(new GetCashSessionReportInput
            {
                OrganizationUnitId = ouId,
                FromBusinessDate = new DateOnly(2026, 8, 19),
                ToBusinessDate = new DateOnly(2026, 8, 22)
            });

            result.Items.Single().Difference.ShouldBe(-20m);
        });
    }

    /// <summary>bkz. REST-220 kuralı - en az 2 kapanmış oturum VE yarısından fazlası açık verdiyse sistematik açık.</summary>
    [Fact]
    public async Task GetCashierComparisonAsync_Should_Flag_Systematic_Shortfall()
    {
        var ouId = Guid.NewGuid();
        var systematicCashierId = Guid.NewGuid();
        var okCashierId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            // systematicCashierId: 3 oturum, 2'si açık veriyor -> sistematik.
            var s1 = await _cashSessionManager.OpenSessionAsync(ouId, systematicCashierId, 100m, systematicCashierId, new DateTime(2026, 8, 20, 10, 0, 0, DateTimeKind.Utc));
            await _cashSessionManager.CloseSessionAsync(s1.Id, 80m, 100m, systematicCashierId, new DateTime(2026, 8, 20, 18, 0, 0, DateTimeKind.Utc));

            var s2 = await _cashSessionManager.OpenSessionAsync(ouId, systematicCashierId, 100m, systematicCashierId, new DateTime(2026, 8, 21, 10, 0, 0, DateTimeKind.Utc));
            await _cashSessionManager.CloseSessionAsync(s2.Id, 90m, 100m, systematicCashierId, new DateTime(2026, 8, 21, 18, 0, 0, DateTimeKind.Utc));

            var s3 = await _cashSessionManager.OpenSessionAsync(ouId, systematicCashierId, 100m, systematicCashierId, new DateTime(2026, 8, 21, 20, 0, 0, DateTimeKind.Utc));
            await _cashSessionManager.CloseSessionAsync(s3.Id, 100m, 100m, systematicCashierId, new DateTime(2026, 8, 21, 21, 0, 0, DateTimeKind.Utc));

            // okCashierId: tek oturum, fazlası var -> sistematik DEĞİL (tek seferlik).
            var s4 = await _cashSessionManager.OpenSessionAsync(ouId, okCashierId, 100m, okCashierId, new DateTime(2026, 8, 20, 10, 0, 0, DateTimeKind.Utc));
            await _cashSessionManager.CloseSessionAsync(s4.Id, 110m, 100m, okCashierId, new DateTime(2026, 8, 20, 18, 0, 0, DateTimeKind.Utc));
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var result = await _cashSessionAppService.GetCashierComparisonAsync(new GetCashSessionReportInput
            {
                OrganizationUnitId = ouId,
                FromBusinessDate = new DateOnly(2026, 8, 19),
                ToBusinessDate = new DateOnly(2026, 8, 23)
            });

            var systematic = result.Single(c => c.CashierUserId == systematicCashierId);
            systematic.SessionCount.ShouldBe(3);
            systematic.NegativeSessionCount.ShouldBe(2);
            systematic.IsSystematicShortfall.ShouldBeTrue();

            var ok = result.Single(c => c.CashierUserId == okCashierId);
            ok.IsSystematicShortfall.ShouldBeFalse();
        });
    }

    [Fact]
    public async Task ExportSessionReportAsync_Should_Return_Csv_With_Header_And_Rows()
    {
        var ouId = Guid.NewGuid();
        var cashierId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            var session = await _cashSessionManager.OpenSessionAsync(ouId, cashierId, 100m, cashierId, new DateTime(2026, 8, 20, 10, 0, 0, DateTimeKind.Utc));
            await _cashSessionManager.CloseSessionAsync(session.Id, 100m, 100m, cashierId, new DateTime(2026, 8, 20, 18, 0, 0, DateTimeKind.Utc));
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var csvBytes = await _cashSessionAppService.ExportSessionReportAsync(new GetCashSessionReportInput
            {
                OrganizationUnitId = ouId,
                FromBusinessDate = new DateOnly(2026, 8, 19),
                ToBusinessDate = new DateOnly(2026, 8, 22)
            });

            var csv = Encoding.UTF8.GetString(csvBytes);
            var lines = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries);

            lines[0].ShouldStartWith("CashSessionId,CashierUserId,CashierName");
            lines.Length.ShouldBe(2); // başlık + 1 satır
            lines[1].ShouldContain(cashierId.ToString());
        });
    }

    [Fact]
    public async Task GetSessionReportAsync_Should_Use_Frozen_Close_Snapshot()
    {
        var ouId = Guid.NewGuid();
        var cashierId = Guid.NewGuid();
        CashSession session = null!;

        await WithUnitOfWorkAsync(async () =>
        {
            session = await _cashSessionManager.OpenSessionAsync(
                ouId, cashierId, 100m, cashierId,
                new DateTime(2026, 8, 20, 10, 0, 0, DateTimeKind.Utc));
            await _cashSessionManager.CloseSessionAsync(
                session.Id,
                countedCash: 140m,
                new CashSessionClosingCalculation(40m, 60m, 20m, 10m, 5m, 10m, 15m, true),
                cashierId,
                new DateTime(2026, 8, 20, 18, 0, 0, DateTimeKind.Utc));

            // Kapanıştan sonra kaynak ödemeler değişse bile mutabakat fotoğrafı değişmemeli.
            _fakeOrderAppService.SetCashSessionPaymentSummary(session.Id, new CashSessionPaymentSummaryDto
            {
                CashAmount = 999m,
                CardAmount = 999m,
                CashTipTotal = 999m
            });
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var result = await _cashSessionAppService.GetSessionReportAsync(new GetCashSessionReportInput
            {
                OrganizationUnitId = ouId,
                FromBusinessDate = new DateOnly(2026, 8, 19),
                ToBusinessDate = new DateOnly(2026, 8, 22)
            });

            var item = result.Items.Single();
            item.ExpectedCash.ShouldBe(140m);
            item.Difference.ShouldBe(0m);
            item.PaymentBreakdown.CashAmount.ShouldBe(40m);
            item.PaymentBreakdown.CardAmount.ShouldBe(60m);
            item.PaymentBreakdown.CashTipTotal.ShouldBe(5m);
            item.PaymentBreakdown.TipsCountTowardCash.ShouldBeTrue();
        });
    }

    [Fact]
    public async Task CloseAsync_Should_Calculate_And_Return_The_Offline_Close_Snapshot()
    {
        var ouId = Guid.NewGuid();
        var cashierId = Guid.NewGuid();
        CashSession session = null!;

        await WithUnitOfWorkAsync(async () =>
        {
            session = await _cashSessionManager.OpenSessionAsync(
                ouId, cashierId, 100m, cashierId, DateTime.UtcNow);
            await _cashSessionManager.AddMovementAsync(
                session.Id, Restaurant.Shared.Enums.CashMovementType.CashTopUp, 20m, "Kasa takviyesi");
            await _cashSessionManager.AddMovementAsync(
                session.Id, Restaurant.Shared.Enums.CashMovementType.CashWithdrawal, 5m, "Kasadan çıkış");
            _fakeOrderAppService.SetCashSessionPaymentSummary(session.Id, new CashSessionPaymentSummaryDto
            {
                CashAmount = 40m,
                CardAmount = 60m,
                CashTipTotal = 10m
            });
        });

        using (_principalAccessor.Change(CreatePrincipal(cashierId)))
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var result = await _cashSessionAppService.CloseAsync(
                    session.Id, new CloseCashSessionDto { CountedCash = 165m });

                result.ExpectedCash.ShouldBe(165m);
                result.Difference.ShouldBe(0m);
                result.PaymentBreakdown.ShouldNotBeNull();
                result.PaymentBreakdown.CashAmount.ShouldBe(40m);
                result.PaymentBreakdown.CashInMovementsTotal.ShouldBe(20m);
                result.PaymentBreakdown.CashOutMovementsTotal.ShouldBe(5m);
                result.PaymentBreakdown.TipsCountTowardCash.ShouldBeTrue();
            });
        }
    }

    private async Task<IdentityUser> CreateTestUserAsync(string userName)
    {
        var user = new IdentityUser(Guid.NewGuid(), userName, $"{userName}@test.local");
        return await _userRepository.InsertAsync(user, autoSave: true);
    }

    private static ClaimsPrincipal CreatePrincipal(Guid userId)
    {
        var identity = new ClaimsIdentity("Test");
        identity.AddClaim(new Claim(AbpClaimTypes.UserId, userId.ToString()));
        return new ClaimsPrincipal(identity);
    }
}
