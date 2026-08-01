using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Linq;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Order.Entities
{
    /// <summary>
    /// Sipariş aggregate root'u. TotalAmount her zaman satırlardan hesaplanır, dışarıdan set
    /// edilemez. Durum geçişleri (REST-98) sabit bir tabloya göre doğrulanır; Cancel() yalnızca
    /// Order tarafındaki durumu değiştirir - stok geri alımı REST-137'nin kapsamında.
    /// </summary>
    public class Order : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        private static readonly Dictionary<OrderStatus, OrderStatus[]> AllowedTransitions = new()
        {
            [OrderStatus.Open] = new[] { OrderStatus.Preparing, OrderStatus.Cancelled },
            [OrderStatus.Preparing] = new[] { OrderStatus.Delivered, OrderStatus.Cancelled },
            [OrderStatus.Delivered] = new[] { OrderStatus.Closed, OrderStatus.Cancelled },
            [OrderStatus.Closed] = Array.Empty<OrderStatus>(),
            [OrderStatus.Cancelled] = Array.Empty<OrderStatus>()
        };

        public string OrderNumber { get; private set; }

        public decimal TotalAmount { get; private set; }

        public OrderStatus Status { get; private set; }

        public Guid? TenantId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        public virtual ICollection<OrderLine> Lines { get; private set; }

        protected Order()
        {
            Lines = new List<OrderLine>();
        }

        public Order(Guid id, Guid organizationUnitId, string orderNumber) : base(id)
        {
            OrganizationUnitId = organizationUnitId;
            SetOrderNumber(orderNumber);

            Lines = new List<OrderLine>();
            TotalAmount = 0;
            Status = OrderStatus.Open;
        }

        public void SetOrderNumber(string orderNumber)
        {
            OrderNumber = Check.NotNullOrWhiteSpace(orderNumber, nameof(orderNumber), OrderConsts.MaxOrderNumberLength);
        }

        public OrderLine AddLine(Guid productId, decimal quantity, decimal unitPrice, decimal? unitCost = null)
        {
            EnsureLinesAreModifiable();

            var line = new OrderLine(productId, quantity, unitPrice, unitCost);
            Lines.Add(line);
            RecalculateTotal();
            return line;
        }

        public void RemoveLine(OrderLine line)
        {
            EnsureLinesAreModifiable();

            if (Lines.Remove(line))
            {
                RecalculateTotal();
            }
        }

        public void UpdateLineQuantity(OrderLine line, decimal quantity)
        {
            EnsureLinesAreModifiable();

            if (!Lines.Contains(line))
            {
                throw new BusinessException(OrderErrorCodes.OrderLineNotFound);
            }

            line.SetQuantity(quantity);
            RecalculateTotal();
        }

        public void UpdateLineUnitPrice(OrderLine line, decimal unitPrice)
        {
            EnsureLinesAreModifiable();

            if (!Lines.Contains(line))
            {
                throw new BusinessException(OrderErrorCodes.OrderLineNotFound);
            }

            line.SetUnitPrice(unitPrice);
            RecalculateTotal();
        }

        /// <summary>Açık -> Hazırlanıyor</summary>
        public void StartPreparing() => TransitionTo(OrderStatus.Preparing);

        /// <summary>Hazırlanıyor -> Teslim Edildi</summary>
        public void MarkDelivered() => TransitionTo(OrderStatus.Delivered);

        /// <summary>Teslim Edildi -> Kapalı</summary>
        public void Close() => TransitionTo(OrderStatus.Closed);

        /// <summary>
        /// Açık/Hazırlanıyor/Teslim Edildi -> İptal. Yalnızca Order'ın kendi durumunu değiştirir;
        /// stok geri alımı (varsa) çağıran tarafın (bkz. REST-137) sorumluluğunda.
        /// </summary>
        public void Cancel() => TransitionTo(OrderStatus.Cancelled);

        private void TransitionTo(OrderStatus target)
        {
            if (!AllowedTransitions[Status].Contains(target))
            {
                throw new BusinessException(OrderErrorCodes.InvalidStatusTransition)
                    .WithData("CurrentStatus", Status)
                    .WithData("TargetStatus", target);
            }

            Status = target;
        }

        private void EnsureLinesAreModifiable()
        {
            if (Status is OrderStatus.Closed or OrderStatus.Cancelled)
            {
                throw new BusinessException(OrderErrorCodes.OrderClosedOrCancelled)
                    .WithData("Status", Status);
            }
        }

        private void RecalculateTotal()
        {
            TotalAmount = Lines.Sum(l => l.LineTotal);
        }
    }
}
