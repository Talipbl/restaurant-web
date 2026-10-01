using Restaurant.Products.Constants;
using System;
using System.Collections.Generic;
using System.Linq;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// Bir seçenek grubuna ait seçeneğin (ekstra malzeme vb.) tenant genelindeki temel tanımını temsil eder. Şube bazlı fiyatlandırma ve satış uygunluğu ilgili şube kayıtları üzerinden yönetilir.
    /// </summary>
    public class ModifierOption : FullAuditedAggregateRoot<Guid>, IMultiTenant
    {
        public Guid ModifierGroupId { get; private set; }

        public string Name { get; private set; }

        public int DisplayOrder { get; private set; }

        public List<ModifierIngredientDelta> IngredientDeltas { get; private set; }

        public Guid? TenantId { get; private set; }

        protected ModifierOption() { }

        public ModifierOption(
            Guid id,
            Guid modifierGroupId,
            string name,
            int displayOrder = 0,
            IEnumerable<ModifierIngredientDelta>? ingredientDeltas = null
        ) : base(id)
        {
            ModifierGroupId = modifierGroupId;
            SetName(name);
            DisplayOrder = displayOrder;
            IngredientDeltas = ingredientDeltas?.ToList() ?? new List<ModifierIngredientDelta>();
        }

        public void SetName(string name)
        {
            Name = Check.NotNullOrWhiteSpace(name, nameof(name), ModifierOptionConsts.MaxNameLength);
        }

        public void SetDisplayOrder(int order)
        {
            DisplayOrder = order;
        }

        public void SetIngredientDeltas(IEnumerable<ModifierIngredientDelta> ingredientDeltas)
        {
            IngredientDeltas.Clear();
            IngredientDeltas.AddRange(ingredientDeltas);
        }
    }
}
