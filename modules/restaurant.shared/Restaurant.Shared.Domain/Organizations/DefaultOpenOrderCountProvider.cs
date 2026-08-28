using System;
using System.Threading.Tasks;

namespace Restaurant.Shared.Organizations
{
    /// <summary>bkz. IOpenOrderCountProvider sınıf üstü açıklaması - Order.Application yüklendiğinde
    /// OrderOpenOrderCountProvider bunu Replace() eder; bu sınıf yalnızca o olmadığı (bugün
    /// gerçekleşmeyen) durumda devreye giren güvenli varsayılandır.</summary>
    public class DefaultOpenOrderCountProvider : IOpenOrderCountProvider
    {
        public Task<int> GetOpenOrderCountAsync(Guid organizationUnitId) => Task.FromResult(0);
    }
}
