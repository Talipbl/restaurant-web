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
    /// bkz. REST-183 - bir ModifierGroup'un seçeneği. BAĞIMSIZ bir aggregate root (ProductVariantPrice
    /// İLE AYNI desen) - EF Core'un owned koleksiyon izlemesi, AYNI SaveChanges içinde bir owned
    /// öğeyi güncelleyip BAŞKA birini eklerken tutarsız davranıp yanlış satıra UPDATE atmaya
    /// çalışıyordu (gözlemlenen concurrency hatası); bağımsız aggregate + kendi repository'si bu
    /// sınıfın tüm ekle/güncelle/sil işlemlerini NORMAL (owned olmayan) entity izlemesine taşıyıp
    /// sorunu bertaraf ediyor.
    ///
    /// bkz. REST-183b - bu sınıf artık SADECE tenant-geneli TANIM (isim, grup, reçete-etkisi).
    /// Fiyat (ExtraCharge) ve satış uygunluğu/aktiflik ŞUBEYE ÖZEL - bkz. ModifierOptionOrganizationUnit
    /// (ProductVariant+ProductOrganizationUnit ayrımıyla AYNI desen). Bir opsiyonun herhangi bir
    /// şubede satılabilmesi için o şube için AÇIKÇA bir ModifierOptionOrganizationUnit satırı
    /// (IsAvailableForSale=true) tanımlanmış olması gerekir - burada tenant-geneli bir fallback/varsayılan
    /// fiyat YOK.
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
