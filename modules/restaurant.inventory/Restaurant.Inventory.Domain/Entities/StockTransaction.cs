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
        /// Sipariş satırını izlemek için kullanılır; sipariş dışı hareketlerde null kalır.
        /// </summary>
        public int? OrderLineId { get; private set; }

        /// <summary>
        /// Hareketi yaratan sipariş satırının kutu ile bulutta aynı olan anahtarı. <see cref="OrderLineId"/>
        /// veritabanının kendi sayısıdır ve kutu ile bulutta farklıdır; bulut satırı bu anahtarla bulur.
        /// </summary>
        public Guid? OrderLineKey { get; private set; }

        /// <summary>
        /// Hareketin bağlı olduğu parti; parti takibi yoksa null kalır.
        /// </summary>
        public Guid? BatchId { get; private set; }

        /// <summary>
        /// Partinin numarası ve son kullanma tarihi. Parti kimliği bu iki değerden türetilir ve geri
        /// çözülemez; partisi olmayan bir veritabanı partiyi bu değerlerle açar.
        /// </summary>
        public string? BatchNumber { get; private set; }

        public DateTime? ExpirationDate { get; private set; }

        /// <summary>
        /// Stok kartının bu hareketten sonraki birim maliyeti. Hareketi yansıtan veritabanı kartın
        /// maliyetini yeniden hesaplamaz, bu değeri yazar.
        /// </summary>
        public decimal? IngredientUnitCostAfter { get; private set; }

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
            string? notes = null,
            Guid? batchId = null,
            Guid? orderLineKey = null,
            string? batchNumber = null,
            DateTime? expirationDate = null,
            decimal? ingredientUnitCostAfter = null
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
            BatchId = batchId;
            OrderLineKey = orderLineKey;
            BatchNumber = batchNumber;
            ExpirationDate = expirationDate;
            IngredientUnitCostAfter = ingredientUnitCostAfter;
        }
    }
}
