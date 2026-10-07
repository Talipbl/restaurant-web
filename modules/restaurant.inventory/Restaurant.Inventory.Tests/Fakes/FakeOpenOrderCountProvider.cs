using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Restaurant.Inventory.Tests.Fakes
{
    /// <summary>
    /// StockCountAppService koca IOrderAppService'i DEĞİL, Shared'ın tek metotluk
    /// IOpenOrderCountProvider sözleşmesini kullanır; Inventory.Tests'in "yalnızca Order.Contracts'a
    /// bağımlı" mimari sınırı tek bir metotla korunur.
    /// </summary>
    public class FakeOpenOrderCountProvider : IOpenOrderCountProvider
    {
        private readonly Dictionary<Guid, int> _openOrderCountsByOu = new();

        public void SetOpenOrderCount(Guid organizationUnitId, int count)
        {
            _openOrderCountsByOu[organizationUnitId] = count;
        }

        public Task<int> GetOpenOrderCountAsync(Guid organizationUnitId)
        {
            return Task.FromResult(_openOrderCountsByOu.TryGetValue(organizationUnitId, out var count) ? count : 0);
        }
    }
}
