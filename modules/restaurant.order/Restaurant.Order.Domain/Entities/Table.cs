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

        /// <summary>
        /// bkz. REST-226 - opsiyonel gruplama etiketi (ör. "Teras", "Salon", "VIP"); masa devir
        /// hızı/doluluk raporunun "masa/bölge karşılaştırması" kabul kriteri için. Boş bırakılırsa
        /// (Department'ın atanmamış varyantları İLE AYNI ilke) rapor bu masayı "Atanmamış" grubunda
        /// toplar - sessizce bir varsayılana düşürülmez.
        /// </summary>
        public string? Zone { get; private set; }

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

        public void SetZone(string? zone)
        {
            Zone = string.IsNullOrWhiteSpace(zone)
                ? null
                : Check.NotNullOrWhiteSpace(zone, nameof(zone), TableConsts.MaxZoneLength);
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
