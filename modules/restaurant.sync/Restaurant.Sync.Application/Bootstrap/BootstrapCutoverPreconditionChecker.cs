using Restaurant.Shared.Organizations;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Sync.Bootstrap;

/// <summary>
/// bkz. REST-319 - geçiş kapalı dönem sınırında yapılır: açık sipariş/adisyon, açık kasa oturumu
/// ve açık iş günü varken aktivasyon yapılmaz (kabul kriteri 5).
///
/// <para>
/// Kontrol <b>sunucuda</b> yapılır, kutunun beyanına güvenilmez. Kutu ağdan kopukken açtığı bir
/// adisyonu bildirememiş olabilir; ama cutover tanım gereği kutunun henüz yazma otoritesi
/// ALMADIĞI andır, dolayısıyla açık kayıtların tek kaynağı buluttur.
/// </para>
///
/// <para>
/// Rapor <b>sayı</b> döner, kayıt kimliği veya kişisel veri değil: "hangi kayıtlar engel"
/// sorusunun cevabı operatöre yeterli olmalı ama loglara adisyon içeriği düşmemelidir.
/// </para>
/// </summary>
public class BootstrapCutoverPreconditionChecker : ITransientDependency
{
    private readonly IOpenOrderCountProvider _openOrderCountProvider;
    private readonly BusinessDayManager _businessDayManager;
    private readonly CashSessionManager _cashSessionManager;

    public BootstrapCutoverPreconditionChecker(
        IOpenOrderCountProvider openOrderCountProvider,
        BusinessDayManager businessDayManager,
        CashSessionManager cashSessionManager)
    {
        _openOrderCountProvider = openOrderCountProvider;
        _businessDayManager = businessDayManager;
        _cashSessionManager = cashSessionManager;
    }

    public virtual async Task<BootstrapCutoverPreconditionResult> CheckAsync(Guid organizationUnitId)
    {
        var openOrderCount = await _openOrderCountProvider.GetOpenOrderCountAsync(organizationUnitId);
        var openSessions = await _cashSessionManager.GetOpenSessionsForBranchAsync(organizationUnitId);
        var isDayOpen = await _businessDayManager.IsDayOpenAsync(organizationUnitId);

        return new BootstrapCutoverPreconditionResult(
            openOrderCount,
            openSessions.Count,
            isDayOpen);
    }

    /// <summary>
    /// Önkoşullar sağlanmıyorsa açık bir iş hatası fırlatır. Sessiz veya kısmi geçiş YOKTUR:
    /// paket üretimi başlamadan durur.
    /// </summary>
    public virtual async Task EnsureSatisfiedAsync(Guid organizationUnitId)
    {
        var result = await CheckAsync(organizationUnitId);

        if (result.IsSatisfied)
        {
            return;
        }

        throw new BusinessException(SyncErrorCodes.BootstrapCutoverPreconditionsFailed)
            .WithData("OrganizationUnitId", organizationUnitId)
            .WithData("OpenOrderCount", result.OpenOrderCount)
            .WithData("OpenCashSessionCount", result.OpenCashSessionCount)
            .WithData("IsBusinessDayOpen", result.IsBusinessDayOpen);
    }
}

/// <summary>
/// bkz. REST-319 - geçiş önkoşullarının sonucu. Sayılar operatöre "neyi kapatmam gerekiyor"
/// sorusunu cevaplar; kayıt kimliği taşımaz.
/// </summary>
public sealed record BootstrapCutoverPreconditionResult(
    int OpenOrderCount,
    int OpenCashSessionCount,
    bool IsBusinessDayOpen)
{
    public bool IsSatisfied => OpenOrderCount == 0 && OpenCashSessionCount == 0 && !IsBusinessDayOpen;
}
