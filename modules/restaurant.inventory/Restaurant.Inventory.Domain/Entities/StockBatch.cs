using Restaurant.Shared.Organizations;
using System;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Inventory.Entities
{
    /// <summary>
    /// Bir <see cref="Ingredient"/>'ın (şube stok kaydı) parti/SKT bazında bakiyesi (bkz. REST-176).
    /// Değerleme birimi DEĞİLDİR - maliyet her zaman <see cref="Ingredient.UnitCost"/> ağırlıklı
    /// ortalamasından okunur (KARAR 1), bu entity yalnızca fiziksel iz sürülebilirlik/SKT içindir.
    ///
    /// "İzlenmeyen kova" kuralı: <see cref="BatchNumber"/> VE <see cref="ExpirationDate"/> ikisi de
    /// null olan TEK bir satır, bir ingredient'in parti bilgisi olmadan hareket eden stoğunu (parti
    /// belirtilmeden yapılan alış/satış, sayım farkı, transfer) temsil eder - ayrı bir kod yolu
    /// DEĞİL, aynı mekanizmanın parçasıdır. Bu sayede her zaman
    /// SUM(StockBatch.Quantity WHERE IngredientId=X) == Ingredient.CurrentStock değişmezi
    /// korunur (bkz. InventoryManager - her stok hareketi ya dated bir partiye ya izlenmeyen
    /// kovaya yazılır, üçüncü bir yol yoktur).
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

        /// <summary>Yalnızca InventoryManager çağırmalı - miktar dışındaki tüm iş kuralları (yeterlilik, negatif stok politikası) orada uygulanır.</summary>
        internal void Increase(decimal quantity)
        {
            Quantity += quantity;
        }

        /// <summary>Yalnızca InventoryManager çağırmalı - bkz. Increase.</summary>
        internal void Decrease(decimal quantity)
        {
            Quantity -= quantity;
        }
    }
}
