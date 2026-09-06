using System;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// Kampanyanın geçerli olduğu şubeyi temsil eder. Liste boş olduğunda kampanya tüm şubelerde geçerli kabul edilir.
    /// </summary>
    public class CampaignOrganizationUnit
    {
        public Guid Id { get; private set; }

        public Guid OrganizationUnitId { get; private set; }

        private CampaignOrganizationUnit() { }

        public CampaignOrganizationUnit(Guid id, Guid organizationUnitId)
        {
            Id = id;
            OrganizationUnitId = organizationUnitId;
        }
    }
}
