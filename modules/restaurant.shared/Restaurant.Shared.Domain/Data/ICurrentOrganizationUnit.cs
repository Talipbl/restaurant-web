using System;

namespace Restaurant.Shared.Data
{
    public interface ICurrentOrganizationUnit
    {
        Guid? Id { get; }
        void Change(Guid? organizationUnitId);
    }
}
