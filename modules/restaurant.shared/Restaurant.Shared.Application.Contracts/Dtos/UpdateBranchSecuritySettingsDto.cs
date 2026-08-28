using System.ComponentModel.DataAnnotations;

namespace Restaurant.Shared.Dtos
{
    public class UpdateBranchSecuritySettingsDto
    {
        /// <summary>bkz. BranchSecuritySettings.Min/MaxInactivityLockTimeoutMinutes (Domain katmanı) - Application.Contracts Domain'e bağımlı olmadığı için burada aynı sınırlar sabit olarak tekrarlanır.</summary>
        [Range(1, 120)]
        public int InactivityLockTimeoutMinutes { get; set; }
    }
}
