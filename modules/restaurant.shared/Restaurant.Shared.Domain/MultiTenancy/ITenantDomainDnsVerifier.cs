using System.Threading.Tasks;

namespace Restaurant.Shared.MultiTenancy;

/// <summary>
/// Kiracı alan adının DNS TXT kaydını doğrulamak için kullanılan hizmet.
/// </summary>
public interface ITenantDomainDnsVerifier
{
    Task<DnsVerificationResult> VerifyTxtRecordAsync(string hostname, string expectedToken);
}
