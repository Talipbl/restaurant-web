using Restaurant.Shared.Enums;

namespace Restaurant.Shared.Dtos
{
    /// <summary>
    /// işletme adımı. Kiracı hakkındaki OLGULAR profile, uygulamanın DAVRANIŞINI
    /// değiştirenler ayara yazılır (bkz. ayrım kuralı).
    /// </summary>
    public class SaveOnboardingBusinessDto
    {
        public BusinessType? BusinessType { get; set; }

        public TenantServiceTypes ServiceTypes { get; set; }

        public int? SeatCapacity { get; set; }

        public int? BranchCount { get; set; }

        public EmployeeRange? EmployeeRange { get; set; }

        /// <summary>IANA/Windows zaman dilimi kimliği. Ayara yazılır (Abp.Timing.Timezone).</summary>
        public string? TimeZone { get; set; }

        /// <summary>Varsayılan arayüz dili. Ayara yazılır (Abp.Localization.DefaultLanguage).</summary>
        public string? DefaultLanguage { get; set; }
    }
}

