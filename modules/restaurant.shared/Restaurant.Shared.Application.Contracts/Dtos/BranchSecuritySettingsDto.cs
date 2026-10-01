using System;

namespace Restaurant.Shared.Dtos
{
    public class BranchSecuritySettingsDto
    {
        public Guid OrganizationUnitId { get; set; }

        public int InactivityLockTimeoutMinutes { get; set; }
    }
}
