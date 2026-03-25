using Restaurant.Shared.Data;
using System;
using Volo.Abp;

namespace Restaurant.Shared.Organizations
{
    public static class OrganizationUnitContextGuard
    {
        public static Guid GetRequiredCurrentOrganizationUnitId(ICurrentOrganizationUnit currentOu)
        {
            if (!currentOu.Id.HasValue)
            {
                throw new BusinessException("Shared:OrganizationUnit:CurrentNotSelected")
                    .WithData("Header", "X-OrganizationUnitId");
            }

            return currentOu.Id.Value;
        }
    }
}
