using System;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// Menünün geçerli olduğu şubeyi temsil eder. Liste boş olduğunda menü tüm şubelerde geçerli kabul edilir.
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
