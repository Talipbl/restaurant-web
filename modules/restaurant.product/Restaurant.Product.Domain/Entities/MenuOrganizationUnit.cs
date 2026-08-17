using System;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// Menü'nün geçerli olduğu tek bir şube. Menu.OrganizationUnits koleksiyonu boşsa menü tenant
    /// geneli (tüm şubelerde) geçerlidir; dolu ise yalnızca listelenen şubelerde geçerlidir (bkz.
    /// Menu.IsTenantWide/IsAvailableIn - RecipeOrganizationUnit İLE AYNI desen).
    /// </summary>
    public class MenuOrganizationUnit
    {
        public Guid Id { get; private set; }

        public Guid OrganizationUnitId { get; private set; }

        private MenuOrganizationUnit() { }

        public MenuOrganizationUnit(Guid id, Guid organizationUnitId)
        {
            Id = id;
            OrganizationUnitId = organizationUnitId;
        }
    }
}
