using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Restaurant.Shared.Organizations;
using Volo.Abp.Features;

namespace Restaurant.SiteController.Tests.Fakes;

/// <summary>
/// Smoke testi iş günü akışını doğrulamaz (onun yeri Shared.Tests), kutuda modüllerin doğru
/// yüklenip yüklenmediğini doğrular. Bu yüzden Order.Tests'teki aynı desen: şubeyi daima açık
/// kabul eden hafif test double'ı.
/// </summary>
public class AlwaysOpenBusinessDayGuard : IBusinessDayGuard
{
    public Task<bool> IsDayOpenAsync(Guid organizationUnitId) => Task.FromResult(true);

    public Task EnsureDayOpenAsync(Guid organizationUnitId) => Task.CompletedTask;
}

/// <summary>Kasiyer için daima açık bir kasa oturumu döndürür (bkz. Order.Tests.FakeCashSessionGuard).</summary>
public class AlwaysOpenCashSessionGuard : ICashSessionGuard
{
    private static readonly Guid SessionId = Guid.Parse("99999999-9999-9999-9999-999999999999");

    public Task<Guid?> GetOpenSessionIdAsync(Guid cashierUserId) => Task.FromResult<Guid?>(SessionId);

    public Task EnsureCashSessionOpenAsync(Guid cashierUserId) => Task.CompletedTask;
}

/// <summary>
/// Bu test host'unda tam Feature Management modülü yüklü değil; boolean özellikler açık kabul
/// edilir. <see cref="GetOrNullAsync"/> null döner, "true" DEĞİL: sayısal değerli bir özellik
/// (ör. azami şube sayısı) okunduğunda "true" int'e çevrilemeyip FormatException fırlatıyordu.
/// Null dönmek, ABP'nin özelliğin kendi varsayılanına düşmesini sağlar.
/// </summary>
public class PermissiveFeatureChecker : IFeatureChecker
{
    public Task<string?> GetOrNullAsync(string name) => Task.FromResult<string?>(null);

    public Task<bool> IsEnabledAsync(string name) => Task.FromResult(true);
}
