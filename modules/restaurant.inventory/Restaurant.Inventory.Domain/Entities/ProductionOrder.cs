using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Linq;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Inventory.Entities
{
    /// <summary>
    /// Üretim/Prep hareketi (bkz. REST-175) - stoklanan bir alt reçetenin (Recipe.OutputIngredientDefinitionId
    /// dolu) bileşenlerinin tüketilip ara ürünün stoğa girmesinin belgesi. GoodsReceipt gibi,
    /// oluşturulduktan sonra DEĞİŞTİRİLEMEZ - bileşen tüketimi (InventoryManager.ConsumeStockAsync)
    /// ve ara ürün girişi (InventoryManager.AddStockAsync), bu belgenin oluşturulmasıyla AYNI işlemde
    /// (tek UOW) ProductionOrderAppService tarafından orkestre edilir. Şube bazlıdır
    /// (IMultiOrganizationUnit) - üretimin yapıldığı şube.
    /// </summary>
    public class ProductionOrder : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public string ProductionNumber { get; private set; }

        public Guid OrganizationUnitId { get; set; }

        public Guid RecipeId { get; private set; }

        /// <summary>Üretim anında Recipe.OutputIngredientDefinitionId'den alınan anlık görüntü (kalıcı geçmiş kaydı).</summary>
        public Guid OutputIngredientDefinitionId { get; private set; }

        public DateTime ProducedAt { get; private set; }

        /// <summary>Planlanan/teorik üretim miktarı (Recipe.PortionUnit cinsinden) - bileşen ihtiyacı BUNDAN hesaplanır.</summary>
        public decimal TargetQuantity { get; private set; }

        /// <summary>Fiilen elde edilen miktar (Recipe.PortionUnit cinsinden) - ara ürünün stoğuna giren miktar BUDUR.</summary>
        public decimal ActualQuantity { get; private set; }

        /// <summary>TargetQuantity - ActualQuantity: pozitifse üretim verimi kaybı, negatifse hedefin üzerinde üretim.</summary>
        public decimal YieldLossQuantity => TargetQuantity - ActualQuantity;

        public string PortionUnit { get; private set; }

        /// <summary>TotalComponentCost / ActualQuantity (bkz. RecalculateCost) - PortionUnit başına gerçek üretim maliyeti.</summary>
        public decimal UnitCost { get; private set; }

        /// <summary>Tüketilen tüm bileşenlerin (gerçek, o anki Ingredient.UnitCost'a göre hesaplanan) toplam maliyeti.</summary>
        public decimal TotalComponentCost { get; private set; }

        public string Currency { get; private set; }

        public string? Notes { get; private set; }

        public Guid? TenantId { get; private set; }

        public virtual ICollection<ProductionOrderLine> Lines { get; private set; }

        protected ProductionOrder()
        {
            Lines = new List<ProductionOrderLine>();
        }

        public ProductionOrder(
            Guid id,
            Guid organizationUnitId,
            Guid recipeId,
            Guid outputIngredientDefinitionId,
            string productionNumber,
            DateTime producedAt,
            decimal targetQuantity,
            decimal actualQuantity,
            string portionUnit,
            string currency,
            string? notes = null
        ) : base(id)
        {
            OrganizationUnitId = organizationUnitId;
            RecipeId = recipeId;
            OutputIngredientDefinitionId = outputIngredientDefinitionId;
            SetProductionNumber(productionNumber);
            ProducedAt = producedAt;
            SetQuantities(targetQuantity, actualQuantity);
            PortionUnit = Check.NotNullOrWhiteSpace(portionUnit, nameof(portionUnit), ProductionOrderConsts.MaxPortionUnitLength);
            Currency = Check.NotNullOrWhiteSpace(currency, nameof(currency), ProductionOrderConsts.MaxCurrencyLength);
            Notes = notes;

            Lines = new List<ProductionOrderLine>();
            TotalComponentCost = 0;
            UnitCost = 0;
        }

        private void SetQuantities(decimal targetQuantity, decimal actualQuantity)
        {
            if (targetQuantity <= 0)
            {
                throw new BusinessException(InventoryErrorCodes.ProductionTargetQuantityMustBePositive)
                    .WithData("TargetQuantity", targetQuantity);
            }

            if (actualQuantity <= 0)
            {
                throw new BusinessException(InventoryErrorCodes.ProductionActualQuantityMustBePositive)
                    .WithData("ActualQuantity", actualQuantity);
            }

            TargetQuantity = targetQuantity;
            ActualQuantity = actualQuantity;
        }

        public void SetProductionNumber(string productionNumber)
        {
            ProductionNumber = Check.NotNullOrWhiteSpace(
                productionNumber, nameof(productionNumber), ProductionOrderConsts.MaxProductionNumberLength);
        }

        /// <summary>
        /// Bileşen tüketim satırı ekler. Yalnızca belge ilk oluşturulurken (AppService.CreateAsync
        /// içinde, insert'ten önce) çağrılmalıdır - GoodsReceipt ile aynı desen, sonradan satır
        /// ekleme/düzenleme API'si BİLEREK sunulmaz.
        /// </summary>
        public ProductionOrderLine AddLine(
            Guid ingredientDefinitionId,
            string unitCode,
            decimal netQuantity,
            decimal wasteRate,
            decimal grossQuantity,
            decimal unitCost,
            decimal totalCost)
        {
            var line = new ProductionOrderLine(ingredientDefinitionId, unitCode, netQuantity, wasteRate, grossQuantity, unitCost, totalCost);
            Lines.Add(line);
            RecalculateCost();
            return line;
        }

        private void RecalculateCost()
        {
            TotalComponentCost = Lines.Sum(l => l.TotalCost);
            UnitCost = ActualQuantity == 0 ? 0 : TotalComponentCost / ActualQuantity;
        }
    }
}
