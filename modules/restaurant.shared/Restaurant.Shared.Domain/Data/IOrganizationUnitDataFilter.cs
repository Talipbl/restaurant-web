using System;
using System.Collections.Generic;
using System.Text;

namespace Restaurant.Shared.Data
{
    public interface IOrganizationUnitDataFilter
    {
        /// <summary>
        /// Current user's accessible Organization Unit Ids (including children).
        /// Empty list means no filter (admin scenario).
        /// </summary>
        List<Guid> OrganizationUnitIds { get; }

        /// <summary>
        /// Sets the accessible organization unit ids for filtering.
        /// </summary>
        void SetOrganizationUnitIds(List<Guid> organizationUnitIds);
    }
}
