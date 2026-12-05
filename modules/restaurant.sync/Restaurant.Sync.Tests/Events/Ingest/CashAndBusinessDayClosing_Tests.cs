using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Restaurant.Order;
using Restaurant.Order.Dtos;
using Restaurant.Order.Services;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using Restaurant.Shared.Settings;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Events;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.SettingManagement;
using Xunit;

namespace Restaurant.Sync.Tests.Events.Ingest;

/// <summary>
/// Kutudan gelen kapanmış kasa oturumu ve iş günü bulutta yeniden hesaplanmadan yazılır. Bulut kendi
/// kayıtlarından yalnız mutabakat işareti ve gün sonu raporu türetir. Kutu tarafı gerçek uygulama
/// servisleriyle çalışır; olaylar kutunun outbox'ından bulut alımına verilir. Test host'unda kutu ve
/// bulut aynı veritabanını kullandığı için bulutun farklı bir kaydı, olay alımından önce bulut tarafına
/// yazılarak kurulur.
/// </summary>
public class CashAndBusinessDayClosing_Tests : SyncEventIngestTestBase
{
    /* ========================================
     * KASA KAPANIŞI
     * ======================================== */

    [Fact]
    public async Task Should_Apply_Box_Closing_Values_When_Cloud_Totals_Differ()
    {
        var (box, shop) = await ArrangeAsync();
        var session = await RunCashSessionAsync(shop, tip: 0m);
        var boxSession = await ReadAsync<CashSession>(shop, session.Id);
        await AddCloudCashMovementAsync(box, session.Id, 7m);

        await IngestStreamAsync(box, shop, SyncEventTypes.CashSession, session.Id);

        var cloud = (await CloudAsync<CashSession>(box.TenantId, session.Id))!;
        cloud.Status.ShouldBe(CashSessionStatus.Closed);
        cloud.ExpectedCash.ShouldBe(boxSession.ExpectedCash);
        cloud.CountedCash.ShouldBe(boxSession.CountedCash);
        cloud.Difference.ShouldBe(boxSession.Difference);
        cloud.ClosingCashInMovementsTotal.ShouldBe(0m);
    }

    [Fact]
    public async Task Should_Flag_Differing_Total_With_Box_And_Cloud_Values_When_Cloud_Totals_Differ()
    {
        var (box, shop) = await ArrangeAsync();
        var session = await RunCashSessionAsync(shop, tip: 0m);
        await AddCloudCashMovementAsync(box, session.Id, 7m);

        await IngestStreamAsync(box, shop, SyncEventTypes.CashSession, session.Id);

        var flag = (await CashDifferenceFlagsAsync(box, session.Id)).ShouldHaveSingleItem();
        flag.ErrorCode.ShouldBe(SyncErrorCodes.EventCashDifference);
        flag.Detail.ShouldBe("CashInMovementsTotal: kutu 0, bulut 7");
        flag.Resolved.ShouldBeFalse();
    }

    [Fact]
    public async Task Should_Not_Flag_When_Cloud_Totals_Match_Closing_Snapshot()
    {
        var (box, shop) = await ArrangeAsync();
        var session = await RunCashSessionAsync(shop, tip: 0m);

        await IngestStreamAsync(box, shop, SyncEventTypes.CashSession, session.Id);

        (await CashDifferenceFlagsAsync(box, session.Id)).ShouldBeEmpty();
        (await CloudAsync<CashSession>(box.TenantId, session.Id))!.OwnerOrganizationUnitId.ShouldBeNull();
    }

    [Fact]
    public async Task Should_Not_Flag_When_Cloud_Tip_Setting_Differs_From_Box_Rule_And_Totals_Match()
    {
        var (box, shop) = await ArrangeAsync();
        var session = await RunCashSessionAsync(shop, tip: 5m);
        var boxRule = (await ReadAsync<CashSession>(shop, session.Id)).ClosingTipsCountTowardCash!.Value;
        using (GetRequiredService<ICurrentTenant>().Change(box.TenantId))
        {
            await WithUow(() => GetRequiredService<ISettingManager>()
                .SetForCurrentTenantAsync(SharedSettings.TipsCountTowardCash, (!boxRule).ToString().ToLowerInvariant(), forceToSet: true));
        }

        await IngestStreamAsync(box, shop, SyncEventTypes.CashSession, session.Id);

        (await CashDifferenceFlagsAsync(box, session.Id)).ShouldBeEmpty();
        (await CloudAsync<CashSession>(box.TenantId, session.Id))!.ClosingTipsCountTowardCash.ShouldBe(boxRule);
    }

    [Fact]
    public async Task Should_Open_One_Flag_When_Same_Closing_Event_Arrives_Twice()
    {
        var (box, shop) = await ArrangeAsync();
        var session = await RunCashSessionAsync(shop, tip: 0m);
        await AddCloudCashMovementAsync(box, session.Id, 7m);
        var requests = await StreamRequestsAsync(box, shop, SyncEventTypes.CashSession, session.Id);

        foreach (var request in requests)
        {
            (await Ingest.SubmitAsync(request)).Accepted.ShouldBeTrue();
        }

        var again = await Ingest.SubmitAsync(requests.Last());

        again.IsDuplicate.ShouldBeTrue();
        (await CashDifferenceFlagsAsync(box, session.Id)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Should_Not_Open_Second_Flag_When_Later_Event_Arrives_For_Closed_Cash_Session()
    {
        var box = await ArrangeBoxAsync();
        var session = NewSession(box);
        await ApplyAsync(box, session, SyncEventTypes.CashSession, 1);
        // Bulutta bu oturuma bağlı ödeme yok; kutunun 50 TL nakit toplamı bulutunkinden farklı.
        session.Close(150m, new CashSessionClosingCalculation(50m, 0m, 0m, 0m, 0m, 0m, 0m, false), DateTime.UtcNow, box.UserId);
        await ApplyAsync(box, session, SyncEventTypes.CashSession, 2);

        var later = await Ingest.SubmitAsync(Event(box, SyncEventTypes.CashSession, session.Id, 3, await BodyAsync(session, box.TenantId)));

        // Kapanışta sahiplik buluta geçtiği için şubenin sonraki olayı bekletilir; kapanış türetmesi yeniden çalışmaz.
        later.Error.ShouldBe(SyncErrorCodes.EventOwnershipMismatch);

        (await CashDifferenceFlagsAsync(box, session.Id)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Should_Keep_One_Flag_When_Closing_Effects_Run_Twice_For_Same_Cash_Session()
    {
        var box = await ArrangeBoxAsync();
        var session = NewSession(box);
        await ApplyAsync(box, session, SyncEventTypes.CashSession, 1);
        session.Close(150m, new CashSessionClosingCalculation(50m, 0m, 0m, 0m, 0m, 0m, 0m, false), DateTime.UtcNow, box.UserId);
        await ApplyAsync(box, session, SyncEventTypes.CashSession, 2);
        (await CashDifferenceFlagsAsync(box, session.Id)).Count.ShouldBe(1);

        await RunClosingEffectsAgainAsync<CashSession>(box, SyncEventTypes.CashSession, session.Id);

        (await CashDifferenceFlagsAsync(box, session.Id)).Count.ShouldBe(1);
    }

    /* ========================================
     * İŞ GÜNÜ VE GÜN SONU RAPORU
     * ======================================== */

    [Fact]
    public async Task Should_Create_Day_End_Report_When_Closed_Business_Day_Is_First_Written()
    {
        var (box, shop) = await ArrangeAsync(withOpenDay: false);
        var day = await RunBusinessDayAsync(shop);
        await ForgetBoxReportAsync(shop, day.Id);

        await IngestStreamAsync(box, shop, SyncEventTypes.BusinessDay, day.Id);

        var report = (await ReportsAsync(box, day.Id)).ShouldHaveSingleItem();
        report.BusinessDayId.ShouldBe(day.Id);
        report.GeneratedByUserId.ShouldBe(box.UserId);
    }

    [Fact]
    public async Task Should_Match_Box_Day_End_Report_Revenue_Payments_And_Order_Count()
    {
        var (box, shop) = await ArrangeAsync(withOpenDay: false);
        var day = await RunBusinessDayAsync(shop);
        var boxReport = (await ReportsAsync(box, day.Id)).Single();
        boxReport.OrderCount.ShouldBe(1);
        boxReport.GrossRevenue.ShouldBeGreaterThan(0m);
        await ForgetBoxReportAsync(shop, day.Id);

        // Günün bütün olayları (sipariş, ödeme, stok, kasa, gün) şube sırasıyla alımdan geçer; bu, kutunun gönderebileceği geçerli bir sıradır.
        await IngestBranchAsync(box, shop);

        var cloudReport = (await ReportsAsync(box, day.Id)).Single();
        cloudReport.Id.ShouldNotBe(boxReport.Id);
        cloudReport.GrossRevenue.ShouldBe(boxReport.GrossRevenue);
        cloudReport.NetRevenueAfterDiscount.ShouldBe(boxReport.NetRevenueAfterDiscount);
        cloudReport.PaymentBreakdownJson.ShouldBe(boxReport.PaymentBreakdownJson);
        cloudReport.OrderCount.ShouldBe(boxReport.OrderCount);
        cloudReport.CashSessionCount.ShouldBe(boxReport.CashSessionCount);
        cloudReport.TotalCashDifference.ShouldBe(boxReport.TotalCashDifference);
    }

    [Fact]
    public async Task Should_Create_One_Report_When_Same_Closing_Event_Arrives_Twice()
    {
        var (box, shop) = await ArrangeAsync(withOpenDay: false);
        var day = await RunBusinessDayAsync(shop);
        await ForgetBoxReportAsync(shop, day.Id);
        var requests = await StreamRequestsAsync(box, shop, SyncEventTypes.BusinessDay, day.Id);

        foreach (var request in requests)
        {
            (await Ingest.SubmitAsync(request)).Accepted.ShouldBeTrue();
        }

        (await Ingest.SubmitAsync(requests.Last())).IsDuplicate.ShouldBeTrue();
        (await ReportsAsync(box, day.Id)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Should_Not_Create_Second_Report_When_Later_Event_Arrives_For_Closed_Business_Day()
    {
        var box = await ArrangeBoxAsync();
        var day = NewDay(box, DateOnly.FromDateTime(DateTime.UtcNow), DateTime.UtcNow.AddHours(-2));
        await ApplyAsync(box, day, SyncEventTypes.BusinessDay, 1);
        day.Close(DateTime.UtcNow, box.UserId);
        await ApplyAsync(box, day, SyncEventTypes.BusinessDay, 2);

        var later = await Ingest.SubmitAsync(Event(box, SyncEventTypes.BusinessDay, day.Id, 3, await BodyAsync(day, box.TenantId)));

        // Kapanışta sahiplik buluta geçtiği için şubenin sonraki olayı bekletilir; kapanış türetmesi yeniden çalışmaz.
        later.Error.ShouldBe(SyncErrorCodes.EventOwnershipMismatch);

        (await ReportsAsync(box, day.Id)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Should_Keep_One_Report_When_Closing_Effects_Run_Twice_For_Same_Business_Day()
    {
        var box = await ArrangeBoxAsync();
        var day = NewDay(box, DateOnly.FromDateTime(DateTime.UtcNow), DateTime.UtcNow.AddHours(-2));
        await ApplyAsync(box, day, SyncEventTypes.BusinessDay, 1);
        day.Close(DateTime.UtcNow, box.UserId);
        await ApplyAsync(box, day, SyncEventTypes.BusinessDay, 2);
        (await ReportsAsync(box, day.Id)).Count.ShouldBe(1);

        await RunClosingEffectsAgainAsync<BusinessDay>(box, SyncEventTypes.BusinessDay, day.Id);

        (await ReportsAsync(box, day.Id)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Should_Keep_Box_Business_Date_When_Cloud_Day_Start_Would_Give_Another_Date()
    {
        var box = await ArrangeBoxAsync();
        // Gece 01:30'da açılan gün, kutunun gün başlangıcına (06:00) göre bir önceki takvim gününe aittir.
        // Bulutta şubenin günü 00:00'da başlıyor: bulut hesaplasaydı tarih 9 Ekim olurdu.
        var openedAt = new DateTime(2026, 10, 9, 1, 30, 0, DateTimeKind.Utc);
        await SetCloudDayStartHourAsync(box, 0);
        (await CloudBusinessDateAsync(box, openedAt)).ShouldBe(new DateOnly(2026, 10, 9));
        var day = NewDay(box, new DateOnly(2026, 10, 8), openedAt);

        await ApplyAsync(box, day, SyncEventTypes.BusinessDay, 1);

        (await CloudAsync<BusinessDay>(box.TenantId, day.Id))!.BusinessDate.ShouldBe(new DateOnly(2026, 10, 8));
    }

    [Fact]
    public async Task Should_Treat_Business_Day_As_Open_On_Cloud_When_Box_Opening_Event_Is_Applied()
    {
        var box = await ArrangeBoxAsync();
        var day = NewDay(box, DateOnly.FromDateTime(DateTime.UtcNow), DateTime.UtcNow);

        await ApplyAsync(box, day, SyncEventTypes.BusinessDay, 1);

        bool isOpen = false;
        using (GetRequiredService<ICurrentTenant>().Change(box.TenantId))
        {
            await WithUnfilteredUow(async () =>
                isOpen = await GetRequiredService<IBusinessDayGuard>().IsDayOpenAsync(box.BranchId));
        }

        isOpen.ShouldBeTrue();
    }

    /* ========================================
     * ŞUBE SINIRI
     * ======================================== */

    [Fact]
    public async Task Should_Reject_Permanently_When_Cash_Movement_Points_To_Other_Branch_Session()
    {
        var box = await ArrangeBoxAsync();
        var other = await ArrangeBoxAsync(box.TenantId);
        var foreignSession = NewSession(other);
        await ApplyAsync(other, foreignSession, SyncEventTypes.CashSession, 1);
        var movement = NewMovement(box, foreignSession.Id);

        var result = await Ingest.SubmitAsync(
            Event(box, SyncEventTypes.CashMovement, movement.Id, 1, await BodyAsync(movement, box.TenantId)));

        result.IsPermanentFailure.ShouldBeTrue();
        result.Error.ShouldBe(SyncErrorCodes.EventScopeMismatch);
        (await CloudAsync<CashMovement>(box.TenantId, movement.Id)).ShouldBeNull();
    }

    [Fact]
    public async Task Should_Wait_When_Cash_Movement_Arrives_Before_Its_Session()
    {
        var box = await ArrangeBoxAsync();
        var session = NewSession(box);
        var movement = NewMovement(box, session.Id);

        // Kutu geçici retten sonra aynı olayı yeniden gönderir.
        var request = Event(box, SyncEventTypes.CashMovement, movement.Id, 1, await BodyAsync(movement, box.TenantId));
        var early = await Ingest.SubmitAsync(request);
        await ApplyAsync(box, session, SyncEventTypes.CashSession, 1);
        var retried = await Ingest.SubmitAsync(request);

        early.IsPermanentFailure.ShouldBeFalse();
        early.Error.ShouldBe(SyncErrorCodes.EventDependencyMissing);
        retried.Accepted.ShouldBeTrue();
    }

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    private async Task<(Box Box, BoxShop Shop)> ArrangeAsync(bool withOpenDay = true)
    {
        var box = await ArrangeBoxAsync();
        var shop = await BoxShop.ArrangeAsync(ServiceProvider, withOpenDay: withOpenDay, tenantId: box.TenantId,
            branchId: box.BranchId, userId: box.UserId, boxId: box.BoxId);
        return (box, shop);
    }

    /// <summary>Kutuda kasa açılır, bir sipariş nakit ödenip kapanır, kasa sayılan nakitle kapanır.</summary>
    private static async Task<CashSessionDto> RunCashSessionAsync(BoxShop shop, decimal tip)
    {
        var sessions = shop.Get<ICashSessionAppService>();
        CashSessionDto session = null!;
        await shop.RunAsync(async () => session = await sessions.OpenAsync(new OpenCashSessionDto { OpeningFloat = 100m }));
        await SellForCashAsync(shop, tip);
        await shop.RunAsync(async () => session = await sessions.CloseAsync(session.Id, new CloseCashSessionDto { CountedCash = 120m }));
        return session;
    }

    /// <summary>Kutuda gün açılır, kasa oturumu çalışır ve kapanır, gün kapanır.</summary>
    private static async Task<BusinessDayDto> RunBusinessDayAsync(BoxShop shop)
    {
        var days = shop.Get<IBusinessDayAppService>();
        BusinessDayDto day = null!;
        await shop.RunAsync(async () => day = await days.OpenAsync());
        await RunCashSessionAsync(shop, tip: 0m);
        await shop.RunAsync(async () => day = await days.CloseAsync());
        return day;
    }

    private static async Task SellForCashAsync(BoxShop shop, decimal tip)
    {
        var orders = shop.Get<IOrderAppService>();
        var order = await shop.OpenWithLineAsync();
        await shop.RunAsync(async () => order = await orders.DeliverLinesDirectlyAsync(order.Id,
            new OrderLineIdsDto { LineIds = order.Lines.Select(x => x.Id).ToList() }));
        await shop.RunAsync(async () => order = await orders.AddPaymentAsync(order.Id,
            new AddPaymentDto { PaymentType = PaymentType.Cash, Amount = order.TotalAmount, Tip = tip }));
        await shop.RunAsync(async () => order = await orders.CloseAsync(order.Id));
    }

    private static Task<T> ReadAsync<T>(BoxShop shop, Guid id) where T : class, Volo.Abp.Domain.Entities.IEntity<Guid> =>
        shop.ReadAsync(() => shop.Get<IRepository<T, Guid>>().GetAsync(id));

    /// <summary>Bulutta kutuda olmayan bir kasa hareketi; bulutun toplamı kutunun kapanış fotoğrafından ayrılır.</summary>
    private async Task AddCloudCashMovementAsync(Box box, Guid sessionId, decimal amount)
    {
        using (GetRequiredService<ICurrentTenant>().Change(box.TenantId))
        using (AsCloudWrite())
        {
            var movement = new CashMovement(Guid.NewGuid(), box.BranchId, sessionId, CashMovementType.CashTopUp, amount, "Bulutta eklenen");
            await WithUnfilteredUow(() => GetRequiredService<IRepository<CashMovement, Guid>>().InsertAsync(movement, autoSave: true));
        }
    }

    /// <summary>Kutunun kendi raporu silinir; bulutun raporu ondan bağımsız üretilmeli.</summary>
    private static Task ForgetBoxReportAsync(BoxShop shop, Guid dayId) =>
        shop.ReadAsync(async () =>
        {
            await shop.Get<IRepository<DayEndReport, Guid>>().HardDeleteAsync(x => x.BusinessDayId == dayId, autoSave: true);
            return true;
        });

    private async Task IngestStreamAsync(Box box, BoxShop shop, string eventType, Guid aggregateId)
    {
        foreach (var request in await StreamRequestsAsync(box, shop, eventType, aggregateId))
        {
            var result = await Ingest.SubmitAsync(request);
            result.Error.ShouldBeNull();
            result.Accepted.ShouldBeTrue();
        }
    }

    /// <summary>
    /// Kapanış türetmesini, kapanış olayının gelen kutusu kaydıyla alımdaki bağlamda bir kez daha çalıştırır.
    /// Olay alımı aynı olayı ve kapanmış kayda gelen sonraki olayı bu noktaya ulaştırmaz; tekrar koruması
    /// yalnız böyle sınanabilir.
    /// </summary>
    private async Task RunClosingEffectsAgainAsync<TEntity>(Box box, string eventType, Guid aggregateId)
        where TEntity : class, Volo.Abp.Domain.Entities.IEntity<Guid>
    {
        var currentOu = GetRequiredService<Restaurant.Shared.Data.ICurrentOrganizationUnit>();
        var previous = currentOu.Id;
        currentOu.Change(box.BranchId);
        try
        {
            using (GetRequiredService<ICurrentTenant>().Change(box.TenantId))
            {
                await WithUnfilteredUow(async () =>
                {
                    var streamId = $"{eventType}/{aggregateId}";
                    var inbox = (await GetRequiredService<IRepository<SyncEventInbox, Guid>>()
                        .GetListAsync(x => x.StreamId == streamId)).OrderBy(x => x.StreamSeq).Last();
                    var entity = await GetRequiredService<IRepository<TEntity, Guid>>().GetAsync(aggregateId);
                    await GetRequiredService<SyncEventClosingEffects>().ApplyAsync(entity, inbox, box.UserId);
                });
            }
        }
        finally
        {
            currentOu.Change(previous);
        }
    }

    /// <summary>Şubenin outbox'ındaki bütün olaylar, şube sırasıyla; kutunun gönderebileceği geçerli bir sıradır.</summary>
    private async Task IngestBranchAsync(Box box, BoxShop shop)
    {
        var events = await shop.ReadAsync(async () =>
            (await shop.Get<IRepository<SyncEventOutbox, Guid>>().GetListAsync(x => x.OrganizationUnitId == shop.BranchId))
                .OrderBy(x => x.BranchSeq).ToList());
        events.ShouldNotBeEmpty();

        foreach (var @event in events)
        {
            var result = await Ingest.SubmitAsync(HttpSyncEventClient.ToRequest(@event.ToEvent(box.BoxId), box.Credential));
            result.Error.ShouldBeNull(@event.StreamId);
            result.Accepted.ShouldBeTrue(@event.StreamId);
        }
    }

    /// <summary>Kutunun outbox'ındaki gerçek olaylar, akış sırasıyla.</summary>
    private static async Task<List<SubmitSyncEventDto>> StreamRequestsAsync(Box box, BoxShop shop, string eventType, Guid aggregateId)
    {
        var streamId = $"{eventType}/{aggregateId}";
        var events = await shop.ReadAsync(async () =>
            (await shop.Get<IRepository<SyncEventOutbox, Guid>>().GetListAsync(x => x.StreamId == streamId))
                .OrderBy(x => x.StreamSeq).ToList());
        events.ShouldNotBeEmpty(streamId);
        return events.Select(x => HttpSyncEventClient.ToRequest(x.ToEvent(box.BoxId), box.Credential)).ToList();
    }

    private async Task<List<SyncException>> CashDifferenceFlagsAsync(Box box, Guid sessionId) =>
        (await FlagsAsync(box.TenantId, sessionId)).Where(x => x.Kind == SyncExceptionKind.CashDifference).ToList();

    private async Task<List<DayEndReport>> ReportsAsync(Box box, Guid dayId)
    {
        List<DayEndReport> reports = null!;
        using (GetRequiredService<ICurrentTenant>().Change(box.TenantId))
        {
            await WithUnfilteredUow(async () =>
                reports = await GetRequiredService<IRepository<DayEndReport, Guid>>().GetListAsync(x => x.BusinessDayId == dayId));
        }

        return reports;
    }

    private async Task SetCloudDayStartHourAsync(Box box, int dayStartHour)
    {
        using (GetRequiredService<ICurrentTenant>().Change(box.TenantId))
        {
            await WithUnfilteredUow(() => GetRequiredService<IRepository<BranchDaySettings, Guid>>()
                .InsertAsync(new BranchDaySettings(box.BranchId, dayStartHour), autoSave: true));
        }
    }

    private async Task<DateOnly> CloudBusinessDateAsync(Box box, DateTime at)
    {
        DateOnly date = default;
        using (GetRequiredService<ICurrentTenant>().Change(box.TenantId))
        {
            await WithUnfilteredUow(async () =>
                date = await GetRequiredService<BusinessDayManager>().ComputeBusinessDateAsync(box.BranchId, at));
        }

        return date;
    }

    private BusinessDay NewDay(Box box, DateOnly businessDate, DateTime openedAt)
    {
        using (GetRequiredService<ICurrentTenant>().Change(box.TenantId))
        {
            var day = new BusinessDay(Guid.NewGuid(), box.BranchId, businessDate, openedAt, box.UserId);
            day.AcquireOwnership(box.BranchId, openedAt, 0);
            return day;
        }
    }

    private CashSession NewSession(Box box)
    {
        using (GetRequiredService<ICurrentTenant>().Change(box.TenantId))
        {
            var session = new CashSession(Guid.NewGuid(), box.BranchId, box.UserId, 100m, DateTime.UtcNow, box.UserId);
            session.AcquireOwnership(box.BranchId, DateTime.UtcNow, 0);
            return session;
        }
    }

    private CashMovement NewMovement(Box box, Guid sessionId)
    {
        using (GetRequiredService<ICurrentTenant>().Change(box.TenantId))
        {
            return new CashMovement(Guid.NewGuid(), box.BranchId, sessionId, CashMovementType.CashTopUp, 10m, "Bozuk para");
        }
    }

    private async Task ApplyAsync(Box box, object entity, string type, long seq)
    {
        var id = (Guid)entity.GetType().GetProperty("Id")!.GetValue(entity)!;
        var result = await Ingest.SubmitAsync(Event(box, type, id, seq, await BodyAsync(entity, box.TenantId)));
        result.Error.ShouldBeNull();
        result.Accepted.ShouldBeTrue();
    }
}
