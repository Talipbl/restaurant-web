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
    /// Sipariş aggregate root'u. Sipariş durumu/yaşam döngüsü kasıtlı olarak burada değil,
    /// ayrı bir story'de (REST-98) ele alınıyor - bu sınıf yalnızca satırları ve toplamı yönetir.
    /// TotalAmount her zaman satırlardan hesaplanır, dışarıdan set edilemez.
    /// </summary>
    public class Order : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public string OrderNumber { get; private set; }

        public decimal TotalAmount { get; private set; }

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
        }

        public void SetOrderNumber(string orderNumber)
        {
            OrderNumber = Check.NotNullOrWhiteSpace(orderNumber, nameof(orderNumber), OrderConsts.MaxOrderNumberLength);
        }

        public OrderLine AddLine(Guid productId, decimal quantity, decimal unitPrice)
        {
            var line = new OrderLine(productId, quantity, unitPrice);
            Lines.Add(line);
            RecalculateTotal();
            return line;
        }

        public void RemoveLine(OrderLine line)
        {
            if (Lines.Remove(line))
            {
                RecalculateTotal();
            }
        }

        public void UpdateLineQuantity(OrderLine line, decimal quantity)
        {
            if (!Lines.Contains(line))
            {
                throw new BusinessException(OrderErrorCodes.OrderLineNotFound);
            }

            line.SetQuantity(quantity);
            RecalculateTotal();
        }

        public void UpdateLineUnitPrice(OrderLine line, decimal unitPrice)
        {
            if (!Lines.Contains(line))
            {
                throw new BusinessException(OrderErrorCodes.OrderLineNotFound);
            }

            line.SetUnitPrice(unitPrice);
            RecalculateTotal();
        }

        private void RecalculateTotal()
        {
            TotalAmount = Lines.Sum(l => l.LineTotal);
        }
    }
}
