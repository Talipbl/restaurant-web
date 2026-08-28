using System;
using System.Threading.Tasks;
using Restaurant.Shared.MultiTenancy;

namespace Restaurant.Shared.Tests.Fakes
{
    /// <summary>
    /// bkz. REST-242 - testlerde gerçek DNS sorgusu yapılmasın diye SharedTestsModule bu test
    /// double'ını kaydeder. Testler ResultFactory'yi değiştirerek istedikleri senaryoyu simüle eder.
    /// </summary>
    public class FakeTenantDomainDnsVerifier : ITenantDomainDnsVerifier
    {
        public Func<string, string, DnsVerificationResult> ResultFactory { get; set; }
            = (_, _) => DnsVerificationResult.RecordNotFound;

        public Task<DnsVerificationResult> VerifyTxtRecordAsync(string hostname, string expectedToken)
        {
            return Task.FromResult(ResultFactory(hostname, expectedToken));
        }
    }
}
