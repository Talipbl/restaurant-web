using System;
using System.Linq;
using System.Threading.Tasks;
using DnsClient;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Shared.MultiTenancy;

public enum DnsVerificationResult
{
    Success,
    RecordNotFound,
    ValueMismatch,
    Timeout
}

public interface ITenantDomainDnsVerifier
{
    Task<DnsVerificationResult> VerifyTxtRecordAsync(string hostname, string expectedToken);
}

public class TenantDomainDnsVerifier : ITenantDomainDnsVerifier, ITransientDependency
{
    private static readonly TimeSpan QueryTimeout = TimeSpan.FromSeconds(5);
    private const int Retries = 2;

    public virtual async Task<DnsVerificationResult> VerifyTxtRecordAsync(string hostname, string expectedToken)
    {
        var lookup = new LookupClient(new LookupClientOptions
        {
            Timeout = QueryTimeout,
            Retries = Retries,
            ThrowDnsErrors = false,
            UseCache = false
        });

        var recordName = TenantDomainVerificationHelper.GetTxtRecordName(hostname);

        IDnsQueryResponse result;
        try
        {
            result = await lookup.QueryAsync(recordName, QueryType.TXT);
        }
        catch (DnsResponseException)
        {
            return DnsVerificationResult.Timeout;
        }
        catch (DnsXidMismatchException)
        {
            return DnsVerificationResult.Timeout;
        }

        var txtValues = result.Answers.TxtRecords()
            .SelectMany(r => r.Text)
            .ToList();

        if (txtValues.Count == 0)
        {
            return DnsVerificationResult.RecordNotFound;
        }

        return txtValues.Any(text => string.Equals(text, expectedToken, StringComparison.Ordinal))
            ? DnsVerificationResult.Success
            : DnsVerificationResult.ValueMismatch;
    }
}

public static class TenantDomainVerificationHelper
{
    private const string TxtRecordPrefix = "_restaurant-verify";

    public static string GetTxtRecordName(string hostname) => $"{TxtRecordPrefix}.{hostname}";
}
