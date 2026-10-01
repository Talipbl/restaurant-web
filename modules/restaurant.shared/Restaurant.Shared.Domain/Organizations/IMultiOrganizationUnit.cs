using System;

namespace Restaurant.Shared.Organizations
{
    public interface IMultiOrganizationUnit
    {
        /// <summary>
        /// Organization Unit Id which this entity belongs to.
        /// </summary>
        Guid OrganizationUnitId { get; set; }
    }
}
