using Restaurant.Shared.Organizations;
using System;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Inventory.Entities
{
    public class StockTransaction : CreationAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public Guid IngredientId { get; private set; }
        public decimal Quantity { get; private set; } // + giriş, - çıkış
        public StockTransactionType Type { get; private set; }
        public string? ReferenceNumber { get; private set; } // Sipariş no, fatura no vs.
        public string? Notes { get; private set; }
        public decimal UnitCost { get; private set; } // İşlem anındaki birim maliyet

        /// <summary>
        /// Order.OrderLine.Id - ReferenceNumber (sipariş no) birden fazla satırı ayırt edemediğinden
        /// (aynı siparişte aynı malzemeyi kullanan birden fazla satır olabilir), hangi hareketin
        /// hangi satırdan kaynaklandığını izlemek için eklendi (bkz. REST-135/195). Sipariş dışı
        /// hareketlerde (alış, manuel düzeltme vs.) null kalır.
        /// </summary>
        public int? OrderLineId { get; private set; }

        public Guid? TenantId { get; private set; }

        public Guid OrganizationUnitId { get; set; }

        // Navigation properties
        public virtual Ingredient Ingredient { get; private set; }

        private StockTransaction() { }

        public StockTransaction(
            Guid id,
            Guid ingredientId,
            decimal quantity,
            StockTransactionType type,
            decimal unitCost,
            Guid organizationUnitId,
            string? referenceNumber = null,
            int? orderLineId = null,
            string? notes = null
        ) : base(id)
        {
            IngredientId = ingredientId;
            Quantity = quantity;
            Type = type;
            UnitCost = unitCost;
            OrganizationUnitId = organizationUnitId;
            ReferenceNumber = referenceNumber;
            OrderLineId = orderLineId;
            Notes = notes;
        }
    }
}
