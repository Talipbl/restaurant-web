using System;
using System.Threading.Tasks;

namespace Restaurant.Shared.Organizations;

/// <summary>Yeni iş günü açılmadan önce host'a özgü ek güvenlik kuralı uygular.</summary>
public interface IBusinessDayOpeningPolicy
{
    Task EnsureCanOpenAsync(Guid organizationUnitId);
}

/// <summary>Bulut ve genel modül host'ları için izin veren varsayılan politika.</summary>
public sealed class AllowBusinessDayOpeningPolicy : IBusinessDayOpeningPolicy
{
    public Task EnsureCanOpenAsync(Guid organizationUnitId) => Task.CompletedTask;
}
