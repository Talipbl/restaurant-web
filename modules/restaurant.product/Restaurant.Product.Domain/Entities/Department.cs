using Restaurant.Products.Constants;
using Restaurant.Shared.Organizations;
using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// bkz. REST-218 - restoranda gelir merkezi (bar/mutfak/kahvaltı/tatlı vb.), şube bazında
    /// tanımlanır. İKİ AYRI kavramla KARIŞTIRILMAMALI:
    ///
    /// 1. <see cref="Restaurant.Shared.Enums.OrganizationType"/>.Department - şube HİYERARŞİSİNDE
    ///    bir seviyedir (Marka → Bölge → Franchise → Departman); ürünün hangi gelir merkezine ait
    ///    olduğuyla İLGİSİZDİR, bir OrganizationUnit düğümünün TÜRÜdür.
    /// 2. <see cref="ProductCategory"/> - MENÜ organizasyonu içindir ("İçecekler" kategorisindeki
    ///    kola bardan, taze sıkma portakal suyu mutfaktan çıkar - kategori ile departman FARKLI
    ///    eksenlerdir).
    ///
    /// Bu entity, ileride gelecek mutfak ekranının (bilinçli olarak Faz 1'de ertelendi) hangi
    /// istasyona sipariş satırı düşeceğini de bu kavram üzerinden çözmesi beklenildiğinden,
    /// yalnızca raporlama değil sipariş yönlendirme ihtiyacı da gözetilerek şube bazında (OU-scoped)
    /// modellendi - <see cref="ProductOrganizationUnit"/> İLE AYNI branch-scoping deseni
    /// (FullAuditedAggregateRoot + IMultiOrganizationUnit).
    /// </summary>
    public class Department : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public string Name { get; private set; }

        public bool IsActive { get; private set; }

        public int DisplayOrder { get; private set; }

        public Guid? TenantId { get; private set; }

        public Guid OrganizationUnitId { get; set; }

        protected Department()
        {
        }

        public Department(Guid id, Guid organizationUnitId, string name) : base(id)
        {
            OrganizationUnitId = organizationUnitId;
            SetName(name);
            IsActive = true;
            DisplayOrder = 0;
        }

        public void SetName(string name)
        {
            Name = Check.NotNullOrWhiteSpace(name, nameof(name), DepartmentConsts.MaxNameLength);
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
