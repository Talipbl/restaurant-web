using Restaurant.Shared.Organizations;
using System;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Inventory.Entities
{
    /// <summary>
    /// bkz. REST-178 - Ingredient.UnitCost her değiştiğinde (AddStockAsync'in ağırlıklı ortalama
    /// hesabı VEYA manuel düzenleme ile) yazılan, geçmişe dönük SENKRON ve UCUZ bir kayıt.
    /// StockTransaction ile aynı felsefe (immutable, append-only) - yalnızca gerçek bir değişiklik
    /// (OldUnitCost != NewUnitCost) olduğunda yazılır, no-op yazma yapılmaz.
    /// </summary>
    public class IngredientCostHistory : CreationAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public Guid IngredientId { get; private set; }

        /// <summary>
        /// Rapor sorguları için denormalize (bkz. GetMostInflatedIngredientsAsync) - Ingredient
        /// şubeye özel olduğundan trend sorgusunda tanım bazlı gruplamayı join'siz yapabilmek için.
        /// </summary>
        public Guid IngredientDefinitionId { get; private set; }

        public decimal OldUnitCost { get; private set; }

        public decimal NewUnitCost { get; private set; }

        public string Currency { get; private set; }

        /// <summary>Sipariş no, fatura no, transfer/üretim no vs. - manuel düzenlemede null.</summary>
        public string? ReferenceNumber { get; private set; }

        /// <summary>Otomatik (AddStockAsync) değişikliklerde dolu, manuel düzenlemede null.</summary>
        public StockTransactionType? TransactionType { get; private set; }

        public Guid? TenantId { get; private set; }

        public Guid OrganizationUnitId { get; set; }

        private IngredientCostHistory() { }

        public IngredientCostHistory(
            Guid id,
            Guid ingredientId,
            Guid ingredientDefinitionId,
            decimal oldUnitCost,
            decimal newUnitCost,
            string currency,
            Guid organizationUnitId,
            string? referenceNumber = null,
            StockTransactionType? transactionType = null
        ) : base(id)
        {
            IngredientId = ingredientId;
            IngredientDefinitionId = ingredientDefinitionId;
            OldUnitCost = oldUnitCost;
            NewUnitCost = newUnitCost;
            Currency = currency;
            OrganizationUnitId = organizationUnitId;
            ReferenceNumber = referenceNumber;
            TransactionType = transactionType;
        }
    }
}
