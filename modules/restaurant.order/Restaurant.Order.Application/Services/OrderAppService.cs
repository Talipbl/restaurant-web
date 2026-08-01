using Microsoft.AspNetCore.Authorization;
using Restaurant.Order.DTOs;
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
using OrderEntity = Restaurant.Order.Entities.Order;
using OrderLineEntity = Restaurant.Order.Entities.OrderLine;

namespace Restaurant.Order.Services
{
    public class OrderAppService : AppService, IOrderAppService
    {
        private readonly IRepository<OrderEntity, Guid> _orderRepository;
        private readonly IRepository<ProductOrganizationUnit, Guid> _productOrganizationUnitRepository;
        private readonly ICurrentOrganizationUnit _currentOu;
        private readonly IDataFilter _dataFilter;
        private readonly OrderManager _orderManager;

        public OrderAppService(
            IRepository<OrderEntity, Guid> orderRepository,
            IRepository<ProductOrganizationUnit, Guid> productOrganizationUnitRepository,
            ICurrentOrganizationUnit currentOu,
            IDataFilter dataFilter,
            OrderManager orderManager)
        {
            _orderRepository = orderRepository;
            _productOrganizationUnitRepository = productOrganizationUnitRepository;
            _currentOu = currentOu;
            _dataFilter = dataFilter;
            _orderManager = orderManager;
        }

        [Authorize(Policy = OrderPermissions.Orders.View)]
        public virtual async Task<OrderDto> GetAsync(Guid id)
        {
            var order = await _orderRepository.GetAsync(id);
            return MapToDto(order);
        }

        [Authorize(Policy = OrderPermissions.Orders.View)]
        public virtual async Task<PagedResultDto<OrderDto>> GetListAsync(GetOrderListDto input)
        {
            var queryable = await _orderRepository.GetQueryableAsync();

            if (input.Status.HasValue)
            {
                queryable = queryable.Where(x => (int)x.Status == input.Status.Value);
            }

            if (!string.IsNullOrWhiteSpace(input.Filter))
            {
                queryable = queryable.Where(x => x.OrderNumber.Contains(input.Filter));
            }

            var totalCount = queryable.Count();

            var sorting = string.IsNullOrWhiteSpace(input.Sorting) ? $"{nameof(OrderEntity.CreationTime)} DESC" : input.Sorting;

            var orders = queryable
                .OrderBy(sorting)
                .Skip(input.SkipCount)
                .Take(input.MaxResultCount)
                .ToList();

            return new PagedResultDto<OrderDto>(totalCount, orders.Select(MapToDto).ToList());
        }

        [Authorize(Policy = OrderPermissions.Orders.Create)]
        public virtual async Task<OrderDto> CreateAsync()
        {
            var organizationUnitId = OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);

            var order = await _orderManager.CreateOrderAsync(organizationUnitId);
            await _orderRepository.InsertAsync(order, autoSave: true);

            return MapToDto(order);
        }

        [Authorize(Policy = OrderPermissions.Orders.AddLine)]
        public virtual async Task<OrderDto> AddLineAsync(Guid id, AddOrderLineDto input)
        {
            var order = await _orderRepository.GetAsync(id);

            await EnsureProductAvailableForSaleAsync(input.ProductId, order.OrganizationUnitId);

            await _orderManager.AddLineAsync(order, input.ProductId, input.Quantity, input.UnitPrice);
            await _orderRepository.UpdateAsync(order, autoSave: true);

            return MapToDto(order);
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

            return MapToDto(order);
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

        /// <summary>
        /// ObjectMapper/Mapster yerine elle eşleme: Lines koleksiyonundaki nullable UnitCost ve
        /// enum Status alanlarının convention-based eşlemeye bırakılmadan, hatasız ve öngörülebilir
        /// şekilde DTO'ya aktarılması için.
        /// </summary>
        private static OrderDto MapToDto(OrderEntity order)
        {
            return new OrderDto
            {
                Id = order.Id,
                OrderNumber = order.OrderNumber,
                TotalAmount = order.TotalAmount,
                Status = (int)order.Status,
                OrganizationUnitId = order.OrganizationUnitId,
                CreationTime = order.CreationTime,
                Lines = order.Lines.Select(MapToDto).ToList()
            };
        }

        private static OrderLineDto MapToDto(OrderLineEntity line)
        {
            return new OrderLineDto
            {
                Id = line.Id,
                ProductId = line.ProductId,
                Quantity = line.Quantity,
                UnitPrice = line.UnitPrice,
                UnitCost = line.UnitCost,
                LineTotal = line.LineTotal
            };
        }
    }
}
