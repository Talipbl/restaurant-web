using Restaurant.Shared.Organizations;
using System;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Inventory.Entities
{
    /// <summary>
    /// Ingredient'in parti ve son kullanma tarihi bazındaki stok kaydıdır. Maliyet içermez;
    /// yalnızca fiziksel iz sürülebilirlik içindir.
    /// </summary>
    public class StockBatch : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public Guid IngredientId { get; private set; }

        /// <summary>Tedarikçi/üretim parti numarası. İzlenmeyen kova için null.</summary>
        public string? BatchNumber { get; private set; }

        /// <summary>Son kullanma tarihi (yalnızca tarih kısmı). İzlenmeyen kova için null.</summary>
        public DateTime? ExpirationDate { get; private set; }

        /// <summary>Bu partiden kalan miktar (Ingredient.BaseUnit cinsinden).</summary>
        public decimal Quantity { get; private set; }

        public DateTime ReceivedAt { get; private set; }

        public Guid? TenantId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        protected StockBatch() { }

        public StockBatch(
            Guid id,
            Guid ingredientId,
            Guid organizationUnitId,
            string? batchNumber,
            DateTime? expirationDate,
            DateTime receivedAt
        ) : base(id)
        {
            IngredientId = ingredientId;
            OrganizationUnitId = organizationUnitId;
            BatchNumber = batchNumber;
            ExpirationDate = expirationDate?.Date;
            ReceivedAt = receivedAt;
            Quantity = 0;
        }

        /// <summary>İzlenmeyen kova mı (parti no ve SKT'siz)?</summary>
        public bool IsUntracked => BatchNumber == null && ExpirationDate == null;

        public bool IsExpired(DateTime asOf) => ExpirationDate.HasValue && ExpirationDate.Value < asOf.Date;

        /// <summary>Yalnızca InventoryManager çağırmalı.</summary>
        internal void Increase(decimal quantity)
        {
            Quantity += quantity;
        }

        /// <summary>Yalnızca InventoryManager çağırmalı.</summary>
        internal void Decrease(decimal quantity)
        {
            Quantity -= quantity;
        }
    }
}
