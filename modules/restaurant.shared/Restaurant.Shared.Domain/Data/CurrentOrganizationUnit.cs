using System;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Shared.Data
{
    public class CurrentOrganizationUnit : ICurrentOrganizationUnit, IScopedDependency
    {
        public Guid? Id { get; private set; }

        public void Change(Guid? organizationUnitId)
        {
            Id = organizationUnitId;
        }
    }
}
