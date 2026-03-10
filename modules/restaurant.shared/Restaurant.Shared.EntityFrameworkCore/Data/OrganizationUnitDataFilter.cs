using System;
using System.Collections.Generic;
using System.Text;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Shared.Data
{
    /// <summary>
    /// Implementation of Organization Unit data filter.
    /// </summary>
    public class OrganizationUnitDataFilter : IOrganizationUnitDataFilter, ISingletonDependency
    {
        private List<Guid> _organizationUnitIds = new();

        public List<Guid> OrganizationUnitIds => _organizationUnitIds;

        public void SetOrganizationUnitIds(List<Guid> organizationUnitIds)
        {
            _organizationUnitIds = organizationUnitIds ?? new List<Guid>();
        }
    }
}
