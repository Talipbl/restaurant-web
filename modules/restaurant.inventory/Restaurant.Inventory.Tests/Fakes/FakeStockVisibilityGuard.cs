using Restaurant.Inventory.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Restaurant.Inventory.Tests.Fakes
{
    /// <summary>
    /// bkz. REST-211 - InventoryTestsModule.ConfigureAuthorization AddAlwaysAllowAuthorization()
    /// cagirdigindan (bkz. REST-208), gercek StockVisibilityGuard'in "izinsiz" dali test host'unda
    /// hic tetiklenemez. Bu sahte, gercek izin sistemiyle ugrasmadan testlerin dogrudan
    /// "su OU su an gizli" senaryosunu kurmasini saglar.
    /// </summary>
    public class FakeStockVisibilityGuard : IStockVisibilityGuard
    {
        private readonly HashSet<Guid> _hiddenOuIds = new();

        public void SetHidden(Guid organizationUnitId, bool hidden)
        {
            if (hidden)
            {
                _hiddenOuIds.Add(organizationUnitId);
            }
            else
            {
                _hiddenOuIds.Remove(organizationUnitId);
            }
        }

        public Task<HashSet<Guid>> GetHiddenOrganizationUnitIdsAsync(IEnumerable<Guid> organizationUnitIds)
        {
            var result = organizationUnitIds.Where(id => _hiddenOuIds.Contains(id)).ToHashSet();
            return Task.FromResult(result);
        }
    }
}
