using Restaurant.Shared.Organizations;
using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Order.Entities
{
    /// <summary>
    /// Şubeye özel salon masası. Order'ın owned koleksiyonu DEĞİL - bir masanın ömrü tek bir
    /// siparişi aşıyor (birden fazla sipariş sırayla aynı masayı kullanır), bu yüzden kendi
    /// repository'si olan bağımsız bir aggregate root (bkz. Supplier - aynı desen).
    /// </summary>
    public class Table : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public string Number { get; private set; }

        public bool IsOccupied { get; private set; }

        public Guid? TenantId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        protected Table() { }

        public Table(Guid id, Guid organizationUnitId, string number) : base(id)
        {
            OrganizationUnitId = organizationUnitId;
            SetNumber(number);
            IsOccupied = false;
        }

        public void SetNumber(string number)
        {
            Number = Check.NotNullOrWhiteSpace(number, nameof(number), TableConsts.MaxNumberLength);
        }

        public void Occupy()
        {
            if (IsOccupied)
            {
                throw new BusinessException(OrderErrorCodes.TableAlreadyOccupied)
                    .WithData("TableNumber", Number);
            }

            IsOccupied = true;
        }

        /// <summary>
        /// Zaten boşsa sessizce geçer (idempotent) - sipariş kapatma/iptal akışının, masa
        /// zaten serbestse bile başarısız olmaması için (bkz. OrderManager.CloseOrderAsync).
        /// </summary>
        public void Release()
        {
            IsOccupied = false;
        }
    }
}
