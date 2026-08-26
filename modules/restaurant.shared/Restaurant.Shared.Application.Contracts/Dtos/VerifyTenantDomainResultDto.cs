namespace Restaurant.Shared.Dtos
{
    public class VerifyTenantDomainResultDto
    {
        public TenantDomainDto Domain { get; set; } = null!;

        public bool Success { get; set; }

        public string? FailureReason { get; set; }
    }
}
