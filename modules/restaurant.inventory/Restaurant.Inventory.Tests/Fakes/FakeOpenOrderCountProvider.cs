using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Restaurant.Inventory.Tests.Fakes
{
    /// <summary>
    /// bkz. REST-264 - StockCountAppService artık koca (30 üyeli) IOrderAppService'i DEĞİL,
    /// Shared'ın tek metotluk IOpenOrderCountProvider sözleşmesini enjekte ediyor; bu, eski
    /// FakeOrderAppService'in (29 NotImplementedException stub'ı) YERİNİ alır - Inventory.Tests'in
    /// "yalnızca Order.Contracts'a bağımlı" mimari sınırı burada da tek bir metotla korunur.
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
