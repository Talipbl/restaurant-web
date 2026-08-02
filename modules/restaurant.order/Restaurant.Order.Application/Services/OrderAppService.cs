using Microsoft.AspNetCore.Authorization;
using Restaurant.Order.DTOs;
using Restaurant.Order.Etos;
using Restaurant.Order.Services;
using Restaurant.Products.Entities;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Dynamic.Core;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EventBus.Local;
using OrderEntity = Restaurant.Order.Entities.Order;

namespace Restaurant.Order.Services
{
    public class OrderAppService : AppService, IOrderAppService
    {
        private readonly IRepository<OrderEntity, Guid> _orderRepository;
        private readonly IRepository<ProductOrganizationUnit, Guid> _productOrganizationUnitRepository;
        private readonly ICurrentOrganizationUnit _currentOu;
        private readonly IDataFilter _dataFilter;
        private readonly OrderManager _orderManager;
        private readonly ILocalEventBus _localEventBus;

        public OrderAppService(
            IRepository<OrderEntity, Guid> orderRepository,
            IRepository<ProductOrganizationUnit, Guid> productOrganizationUnitRepository,
            ICurrentOrganizationUnit currentOu,
            IDataFilter dataFilter,
            OrderManager orderManager,
            ILocalEventBus localEventBus)
        {
            _orderRepository = orderRepository;
            _productOrganizationUnitRepository = productOrganizationUnitRepository;
            _currentOu = currentOu;
            _dataFilter = dataFilter;
            _orderManager = orderManager;
            _localEventBus = localEventBus;
        }

        [Authorize(Policy = OrderPermissions.Orders.View)]
        public virtual async Task<OrderDto> GetAsync(Guid id)
        {
            var order = await _orderRepository.GetAsync(id);
            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        [Authorize(Policy = OrderPermissions.Orders.View)]
        public virtual async Task<PagedResultDto<OrderDto>> GetListAsync(GetOrderListDto input)
        {
            var queryable = await _orderRepository.GetQueryableAsync();

            if (input.Status.HasValue)
            {
                queryable = queryable.Where(x => (int)x.Status == input.Status.Value);
            }

            if (input.ServiceType.HasValue)
            {
                queryable = queryable.Where(x => (int)x.ServiceType == input.ServiceType.Value);
            }

            if (!string.IsNullOrWhiteSpace(input.Filter))
            {
                queryable = queryable.Where(x => x.OrderNumber.Contains(input.Filter));
            }

            if (input.FromDate.HasValue)
            {
                queryable = queryable.Where(x => x.CreationTime >= input.FromDate.Value.Date);
            }

            if (input.ToDate.HasValue)
            {
                queryable = queryable.Where(x => x.CreationTime < input.ToDate.Value.Date.AddDays(1));
            }

            var totalCount = queryable.Count();

            var sorting = string.IsNullOrWhiteSpace(input.Sorting) ? $"{nameof(OrderEntity.CreationTime)} DESC" : input.Sorting;

            var orders = queryable
                .OrderBy(sorting)
                .Skip(input.SkipCount)
                .Take(input.MaxResultCount)
                .ToList();

            var dtos = orders.Select(x => ObjectMapper.Map<OrderEntity, OrderDto>(x)).ToList();

            return new PagedResultDto<OrderDto>(totalCount, dtos);
        }

        [Authorize(Policy = OrderPermissions.Orders.Create)]
        public virtual async Task<OrderDto> CreateAsync(CreateOrderDto input)
        {
            var organizationUnitId = OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);

            var order = await _orderManager.CreateOrderAsync(
                organizationUnitId, (ServiceType)input.ServiceType, input.TableId);
            await _orderRepository.InsertAsync(order, autoSave: true);

            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        [Authorize(Policy = OrderPermissions.Orders.AddLine)]
        public virtual async Task<OrderDto> AddLineAsync(Guid id, AddOrderLineDto input)
        {
            var order = await _orderRepository.GetAsync(id);

            await EnsureProductAvailableForSaleAsync(input.ProductId, order.OrganizationUnitId);

            await _orderManager.AddLineAsync(order, input.ProductId, input.Quantity, input.UnitPrice);
            await _orderRepository.UpdateAsync(order, autoSave: true);

            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        [Authorize(Policy = OrderPermissions.Orders.RemoveLine)]
        public virtual async Task<OrderDto> RemoveLineAsync(Guid id, int lineId)
        {
            var order = await _orderRepository.GetAsync(id);

            var line = order.Lines.FirstOrDefault(x => x.Id == lineId);
            if (line == null)
            {
                throw new BusinessException(OrderErrorCodes.OrderLineNotFound)
                    .WithData("OrderId", id)
                    .WithData("LineId", lineId);
            }

            order.RemoveLine(line);
            await _orderRepository.UpdateAsync(order, autoSave: true);

            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        [Authorize(Policy = OrderPermissions.Orders.Close)]
        public virtual async Task<OrderDto> CloseAsync(Guid id)
        {
            var order = await _orderRepository.GetAsync(id);

            await _orderManager.CloseOrderAsync(order);
            await _orderRepository.UpdateAsync(order, autoSave: true);

            await _localEventBus.PublishAsync(new OrderCompletedEto
            {
                OrderId = order.Id,
                OrganizationUnitId = order.OrganizationUnitId,
                OrderNumber = order.OrderNumber,
                CompletedAt = Clock.Now,
                Lines = MapLines(order)
            });

            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        [Authorize(Policy = OrderPermissions.Orders.Cancel)]
        public virtual async Task<OrderDto> CancelAsync(Guid id)
        {
            var order = await _orderRepository.GetAsync(id);

            await _orderManager.CancelOrderAsync(order);
            await _orderRepository.UpdateAsync(order, autoSave: true);

            await _localEventBus.PublishAsync(new OrderCancelledEto
            {
                OrderId = order.Id,
                OrganizationUnitId = order.OrganizationUnitId,
                OrderNumber = order.OrderNumber,
                CancelledAt = Clock.Now,
                Lines = MapLines(order)
            });

            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        private static List<OrderLineEto> MapLines(OrderEntity order)
        {
            return order.Lines
                .Select(l => new OrderLineEto { ProductId = l.ProductId, Quantity = l.Quantity })
                .ToList();
        }

        /// <summary>
        /// Şube açıkça parametre olarak geldiğinden (order.OrganizationUnitId), ambient/current-OU'ya
        /// göre çalışan global IMultiOrganizationUnit filtresi burada bilinçli olarak devre dışı
        /// bırakılır (bkz. ProductAvailabilityAppService - aynı desen).
        /// </summary>
        private async Task EnsureProductAvailableForSaleAsync(Guid productId, Guid organizationUnitId)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var link = await _productOrganizationUnitRepository.FirstOrDefaultAsync(
                    x => x.ProductId == productId && x.OrganizationUnitId == organizationUnitId);

                if (link is not { IsAvailableForSale: true })
                {
                    throw new BusinessException(OrderErrorCodes.ProductNotAvailableForSale)
                        .WithData("ProductId", productId)
                        .WithData("OrganizationUnitId", organizationUnitId);
                }
            }
        }
    }
}
