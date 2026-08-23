using Restaurant.Shared;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp;

namespace Restaurant.Inventory.Tests.Fakes
{
    /// <summary>
    /// bkz. REST-215 - InventoryManager artık her stok-etkili adımda IBusinessDayGuard.EnsureDayOpenAsync
    /// çağırıyor (FakeOrderAppService/FakeStockVisibilityGuard ile AYNI desen - bu paket iş günü
    /// akışını değil stok davranışını doğruluyor, bu yüzden varsayılan olarak TÜM şubeler açık).
    /// </summary>
    public class FakeBusinessDayGuard : IBusinessDayGuard
    {
        private readonly HashSet<Guid> _closedOrganizationUnitIds = new();

        public void SetClosed(Guid organizationUnitId) => _closedOrganizationUnitIds.Add(organizationUnitId);

        public void SetOpen(Guid organizationUnitId) => _closedOrganizationUnitIds.Remove(organizationUnitId);

        public Task<bool> IsDayOpenAsync(Guid organizationUnitId)
        {
            return Task.FromResult(!_closedOrganizationUnitIds.Contains(organizationUnitId));
        }

        public Task EnsureDayOpenAsync(Guid organizationUnitId)
        {
            if (_closedOrganizationUnitIds.Contains(organizationUnitId))
            {
                throw new BusinessException(SharedErrorCodes.BusinessDayNotOpen)
                    .WithData("OrganizationUnitId", organizationUnitId);
            }

            return Task.CompletedTask;
        }
    }
}
