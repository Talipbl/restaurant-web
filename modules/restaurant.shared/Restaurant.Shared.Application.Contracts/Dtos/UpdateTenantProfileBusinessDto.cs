using Restaurant.Shared.Enums;

namespace Restaurant.Shared.Dtos
{
    /// <summary>bkz. REST-272 - işletme bölümü.</summary>
    public class UpdateTenantProfileBusinessDto
    {
        public BusinessType? BusinessType { get; set; }

        public TenantServiceTypes ServiceTypes { get; set; }

        public int? SeatCapacity { get; set; }

        public int? BranchCount { get; set; }

        public EmployeeRange? EmployeeRange { get; set; }
    }
}
