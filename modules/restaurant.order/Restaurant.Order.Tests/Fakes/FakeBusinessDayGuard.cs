using Restaurant.Shared;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp;

namespace Restaurant.Order.Tests.Fakes
{
    /// <summary>
    /// bkz. REST-215 - OrderManager artık her satış-etkili adımda IBusinessDayGuard.EnsureDayOpenAsync
    /// çağırıyor. Bu paketteki testler iş günü açma/kapama akışını (bkz.
    /// Restaurant.Shared.Tests.DomainServices.BusinessDayManager_Tests) doğrulamıyor - sadece
    /// sipariş davranışını doğruluyor - bu yüzden varsayılan olarak TÜM şubeleri açık kabul eden bu
    /// hafif test double'ı kullanılır (FakeOrderAppService/FakeStockVisibilityGuard ile AYNI desen).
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
