using System;
using System.Threading.Tasks;

namespace Restaurant.Shared.Organizations
{
    /// <summary>
    /// Order.Application yüklendiğinde OrderOpenOrderCountProvider bunu Replace() eder; bu sınıf yalnızca
    /// Order modülü yüklenmediğinde devreye giren güvenli varsayılandır.
    /// </summary>
    public class DefaultOpenOrderCountProvider : IOpenOrderCountProvider
    {
        public Task<int> GetOpenOrderCountAsync(Guid organizationUnitId) => Task.FromResult(0);
    }
}
