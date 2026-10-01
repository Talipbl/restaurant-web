namespace Restaurant.Shared.MultiTenancy;

public enum DnsVerificationResult
{
    Success,
    RecordNotFound,
    ValueMismatch,
    Timeout
}
