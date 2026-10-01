using Restaurant.Products.Constants;
using Restaurant.Products.Enums;
using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// Ürünlere atanabilen opsiyon ve ek malzeme gruplarını temsil eder. Seçenekleri bağımsız ModifierOption varlıkları olarak yönetilir.
    /// </summary>
    public class ModifierGroup : FullAuditedAggregateRoot<Guid>, IMultiTenant
    {
        public string Name { get; private set; }

        public string Code { get; private set; }

        /// <summary>Bu gruptan seçim yapmanın zorunlu olup olmadığını belirtir.</summary>
        public bool IsRequired { get; private set; }

        public ModifierSelectionType SelectionType { get; private set; }

        public int DisplayOrder { get; private set; }

        public bool IsActive { get; private set; }

        public Guid? TenantId { get; private set; }

        private ModifierGroup() { }

        public ModifierGroup(
            Guid id,
            string name,
            string code,
            bool isRequired,
            ModifierSelectionType selectionType,
            int displayOrder = 0
        ) : base(id)
        {
            SetName(name);
            SetCode(code);
            IsRequired = isRequired;
            SelectionType = selectionType;
            DisplayOrder = displayOrder;
            IsActive = true;
        }

        public void SetName(string name)
        {
            Name = Check.NotNullOrWhiteSpace(name, nameof(name), ModifierGroupConsts.MaxNameLength);
        }

        public void SetCode(string code)
        {
            Code = Check.NotNullOrWhiteSpace(code, nameof(code), ModifierGroupConsts.MaxCodeLength);
        }

        public void SetRequired(bool isRequired)
        {
            IsRequired = isRequired;
        }

        public void SetSelectionType(ModifierSelectionType selectionType)
        {
            SelectionType = selectionType;
        }

        public void SetDisplayOrder(int order)
        {
            DisplayOrder = order;
        }

        public void Activate()
        {
            IsActive = true;
        }

        public void Deactivate()
        {
            IsActive = false;
        }
    }
}
