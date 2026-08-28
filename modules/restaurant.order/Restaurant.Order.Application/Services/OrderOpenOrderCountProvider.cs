using Restaurant.Order.Repositories;
using Restaurant.Shared.Data;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using System;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Order.Services
{
    public class OrderOpenOrderCountProvider : IOpenOrderCountProvider, ITransientDependency
    {
        private readonly IOrderRepository _orderRepository;
        private readonly IDataFilter _dataFilter;

        public OrderOpenOrderCountProvider(IOrderRepository orderRepository, IDataFilter dataFilter)
        {
            _orderRepository = orderRepository;
            _dataFilter = dataFilter;
        }

        public async Task<int> GetOpenOrderCountAsync(Guid organizationUnitId)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var openOrders = await _orderRepository.GetListAsync(
                    status: (int)OrderStatus.Open, maxResultCount: int.MaxValue);

                return openOrders.Count(o => o.OrganizationUnitId == organizationUnitId);
            }
        }
    }
}
