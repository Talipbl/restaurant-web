using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Restaurant.Order.Services;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Entities;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.Timing;

namespace Restaurant.Sync.Events;

/// <summary>
/// Kutudan gelen kapanmış kasa oturumu ve iş günü için bulutun kendi türettikleri: kasa farkı işareti ve
/// gün sonu raporu. Kapanış olayı kutuda, şubenin kendinden önceki bütün olayları bulutta kabul
/// edilmeden gönderilmez; bu yüzden burada okunan ödeme, kasa hareketi ve sipariş kayıtları kapanış
/// anındaki hâlleriyle bulutta durur.
/// </summary>
public class SyncEventClosingEffects : ITransientDependency
{
    private readonly IOrderAppService _orders;
    private readonly CashSessionManager _cashSessions;
    private readonly DayEndReportManager _reports;
    private readonly DayEndReportGenerator _reportGenerator;
    private readonly IRepository<SyncException, Guid> _exceptions;
    private readonly IDataFilter _dataFilter;
    private readonly IGuidGenerator _guids;
    private readonly IClock _clock;

    public SyncEventClosingEffects(
        IOrderAppService orders,
        CashSessionManager cashSessions,
        DayEndReportManager reports,
        DayEndReportGenerator reportGenerator,
        IRepository<SyncException, Guid> exceptions,
        IDataFilter dataFilter,
        IGuidGenerator guids,
        IClock clock)
    {
        _orders = orders;
        _cashSessions = cashSessions;
        _reports = reports;
        _reportGenerator = reportGenerator;
        _exceptions = exceptions;
        _dataFilter = dataFilter;
        _guids = guids;
        _clock = clock;
    }

    /// <summary>
    /// Olay uygulandıktan ve bekletme işaretleri çözüldükten sonra, aynı iş biriminde çağrılır. Aynı
    /// kapanış ikinci kez gelirse ikinci bir işaret ya da rapor üretmez.
    /// </summary>
    public virtual async Task ApplyAsync(object entity, SyncEventInbox inbox, Guid? actorUserId)
    {
        // Yansıtma silinmiş kayıtları ve başka şubelerin kayıtlarını görmek için iki filtreyi kapatır.
        // Kutu hesabını kendi şubesinin silinmemiş kayıtlarından yapar; bulut da öyle yapar. Şube filtresi
        // açılmazsa rapor sorgusu kiracının bütün şubelerinin siparişlerini belleğe alır. Geçerli şube,
        // olayı gönderen kutunun şubesidir.
        using (_dataFilter.Enable<Volo.Abp.ISoftDelete>())
        using (_dataFilter.Enable<IMultiOrganizationUnit>())
        {
            switch (entity)
            {
                case CashSession { Status: CashSessionStatus.Closed } session:
                    await FlagCashDifferenceAsync(session, inbox);
                    break;
                case BusinessDay { Status: BusinessDayStatus.Closed } day:
                    await GenerateDayEndReportAsync(day, actorUserId);
                    break;
            }
        }
    }

    /// <summary>
    /// Kutunun kapanış fotoğrafındaki toplamları bulutun kendi ödeme ve kasa hareketi kayıtlarıyla
    /// karşılaştırır. Kutunun değeri her durumda kalır; fark yalnız mutabakat için işaretlenir.
    /// </summary>
    private async Task FlagCashDifferenceAsync(CashSession session, SyncEventInbox inbox)
    {
        // Kapanış fotoğrafı olmayan oturumda karşılaştırılacak kutu toplamı yoktur.
        var box = session.GetClosingCalculation();
        if (box == null ||
            await _exceptions.FindAsync(x => x.AggregateId == session.Id && x.Kind == SyncExceptionKind.CashDifference) != null)
        {
            return;
        }

        var payments = await _orders.GetCashSessionPaymentSummaryAsync(session.Id);
        var (cashIn, cashOut) = await _cashSessions.GetMovementTotalsAsync(session.Id);

        var differences = new List<string>();
        Compare(differences, nameof(box.CashAmount), box.CashAmount, payments.CashAmount);
        Compare(differences, nameof(box.CardAmount), box.CardAmount, payments.CardAmount);
        Compare(differences, nameof(box.MealCardAmount), box.MealCardAmount, payments.MealCardAmount);
        Compare(differences, nameof(box.OtherAmount), box.OtherAmount, payments.OtherAmount);
        Compare(differences, nameof(box.CashTipTotal), box.CashTipTotal, payments.CashTipTotal);
        Compare(differences, nameof(box.CashInMovementsTotal), box.CashInMovementsTotal, cashIn);
        Compare(differences, nameof(box.CashOutMovementsTotal), box.CashOutMovementsTotal, cashOut);

        if (differences.Count == 0)
        {
            return;
        }

        await _exceptions.InsertAsync(
            new SyncException(_guids.Create(), inbox, session.Id, SyncExceptionKind.CashDifference,
                SyncErrorCodes.EventCashDifference, string.Join("; ", differences), _clock.Now),
            autoSave: true);
    }

    private static void Compare(List<string> differences, string name, decimal box, decimal cloud)
    {
        if (box != cloud)
        {
            // Ölçek farkı (7 ile 7.0000) okunan değeri değiştirmesin diye sayılar sondaki sıfırlar olmadan yazılır.
            differences.Add($"{name}: kutu {Format(box)}, bulut {Format(cloud)}");
        }
    }

    private static string Format(decimal value) => value.ToString("0.############", CultureInfo.InvariantCulture);

    /// <summary>
    /// Raporu günü kutuda kapatan kullanıcı adına üretir; bu, bulutun günü kendisi kapattığındaki
    /// davranışla aynıdır.
    /// </summary>
    private async Task GenerateDayEndReportAsync(BusinessDay day, Guid? actorUserId)
    {
        if (await _reports.FindByBusinessDayIdAsync(day.Id) != null)
        {
            return;
        }

        await _reportGenerator.GenerateForClosedDayAsync(day, actorUserId ?? day.ClosedByUserId!.Value);
    }
}
