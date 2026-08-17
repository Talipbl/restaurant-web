using System;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// Kampanya'nın geçerli olduğu tek bir şube. Campaign.OrganizationUnits koleksiyonu boşsa
    /// kampanya tenant geneli (tüm şubelerde) geçerlidir; dolu ise yalnızca listelenen şubelerde
    /// geçerlidir (bkz. Campaign.IsTenantWide/IsAvailableIn - MenuOrganizationUnit İLE AYNI desen).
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
