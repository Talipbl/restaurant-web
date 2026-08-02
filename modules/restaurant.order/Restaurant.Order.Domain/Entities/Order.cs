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

        public ServiceType ServiceType { get; private set; }

        /// <summary>Yalnızca ServiceType=DineIn iken set edilebilir (bkz. SetServiceType).</summary>
        public Guid? TableId { get; private set; }

        public Guid? TenantId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        public virtual ICollection<OrderLine> Lines { get; private set; }

        public virtual ICollection<Payment> Payments { get; private set; }

        protected Order()
        {
            Lines = new List<OrderLine>();
            Payments = new List<Payment>();
        }

        public Order(
            Guid id,
            Guid organizationUnitId,
            string orderNumber,
            ServiceType serviceType = ServiceType.Takeaway,
            Guid? tableId = null
        ) : base(id)
        {
            OrganizationUnitId = organizationUnitId;
            SetOrderNumber(orderNumber);
            SetServiceType(serviceType, tableId);

            Lines = new List<OrderLine>();
            Payments = new List<Payment>();
            TotalAmount = 0;
            Status = OrderStatus.Open;
        }

        public void SetOrderNumber(string orderNumber)
        {
            OrderNumber = Check.NotNullOrWhiteSpace(orderNumber, nameof(orderNumber), OrderConsts.MaxOrderNumberLength);
        }

        /// <summary>
        /// Salon (DineIn) siparişte masa zorunlu; diğer servis tiplerinde (Takeaway/PickUp)
        /// masa set edilemez. Masa doluluk takibi (Occupy/Release) burada değil, ayrı bir
        /// aggregate olan Table üzerinde, OrderManager tarafından koordine edilir (REST-128).
        /// </summary>
        private void SetServiceType(ServiceType serviceType, Guid? tableId)
        {
            if (serviceType == ServiceType.DineIn)
            {
                if (tableId == null)
                {
                    throw new BusinessException(OrderErrorCodes.TableRequiredForDineIn);
                }
            }
            else if (tableId != null)
            {
                throw new BusinessException(OrderErrorCodes.TableNotAllowedForServiceType)
                    .WithData("ServiceType", serviceType);
            }

            ServiceType = serviceType;
            TableId = tableId;
        }

        public OrderLine AddLine(Guid productId, decimal quantity, decimal unitPrice, decimal? unitCost = null)
        {
            EnsureModifiable();

            var line = new OrderLine(productId, quantity, unitPrice, unitCost);
            Lines.Add(line);
            RecalculateTotal();
            return line;
        }

        public void RemoveLine(OrderLine line)
        {
            EnsureModifiable();

            if (Lines.Remove(line))
            {
                RecalculateTotal();
            }
        }

        public void UpdateLineQuantity(OrderLine line, decimal quantity)
        {
            EnsureModifiable();

            if (!Lines.Contains(line))
            {
                throw new BusinessException(OrderErrorCodes.OrderLineNotFound);
            }

            line.SetQuantity(quantity);
            RecalculateTotal();
        }

        public void UpdateLineUnitPrice(OrderLine line, decimal unitPrice)
        {
            EnsureModifiable();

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

        /// <summary>Teslim Edildi -> Kapalı. Yalnızca tam ödenmiş siparişler kapatılabilir.</summary>
        public void Close()
        {
            EnsureFullyPaid();
            TransitionTo(OrderStatus.Closed);
        }

        /// <summary>
        /// Açık/Hazırlanıyor/Teslim Edildi -> İptal. Yalnızca Order'ın kendi durumunu değiştirir;
        /// stok geri alımı (varsa) çağıran tarafın (bkz. REST-137) sorumluluğunda.
        /// </summary>
        public void Cancel() => TransitionTo(OrderStatus.Cancelled);

        /// <summary>
        /// Siparişe ödeme kaydeder (kısmi ödeme dahil). Toplam ödeme TotalAmount'ı aşarsa reddedilir.
        /// PaidAt çağıran taraftan gelir (bkz. sınıf üstü açıklama).
        /// </summary>
        public Payment AddPayment(PaymentType paymentType, decimal amount, DateTime paidAt)
        {
            EnsureModifiable();

            var amountPaidAfter = CalculateAmountPaid() + amount;
            if (amountPaidAfter > TotalAmount)
            {
                throw new BusinessException(OrderErrorCodes.PaymentExceedsOrderTotal)
                    .WithData("TotalAmount", TotalAmount)
                    .WithData("AmountPaid", CalculateAmountPaid())
                    .WithData("Amount", amount);
            }

            var payment = new Payment(paymentType, amount, paidAt);
            Payments.Add(payment);
            return payment;
        }

        public decimal CalculateAmountPaid()
        {
            return Payments.Sum(p => p.Amount);
        }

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

        private void EnsureModifiable()
        {
            if (Status is OrderStatus.Closed or OrderStatus.Cancelled)
            {
                throw new BusinessException(OrderErrorCodes.OrderClosedOrCancelled)
                    .WithData("Status", Status);
            }
        }

        private void EnsureFullyPaid()
        {
            if (CalculateAmountPaid() < TotalAmount)
            {
                throw new BusinessException(OrderErrorCodes.OrderNotFullyPaid)
                    .WithData("TotalAmount", TotalAmount)
                    .WithData("AmountPaid", CalculateAmountPaid());
            }
        }

        private void RecalculateTotal()
        {
            TotalAmount = Lines.Sum(l => l.LineTotal);
        }
    }
}
