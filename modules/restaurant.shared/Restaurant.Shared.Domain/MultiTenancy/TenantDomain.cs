using System;
using Restaurant.Shared.Enums;
using Volo.Abp.Domain.Entities.Auditing;

namespace Restaurant.Shared.MultiTenancy;

/// <summary>
/// Bir kiracıya bağlanmış özel alan adı.
/// </summary>
public class TenantDomain : FullAuditedAggregateRoot<Guid>
{
    public Guid TenantId { get; private set; }

    /// <summary>Normalize edilmiş (lowercase, punycode) hostname. Benzersizdir.</summary>
    public string Hostname { get; private set; } = string.Empty;

    /// <summary>Kiracı başına en fazla bir tane olabilir (bkz. TenantDomainManager.SetPrimaryAsync).</summary>
    public bool IsPrimary { get; private set; }

    public TenantDomainStatus Status { get; private set; }

    /// <summary>DNS TXT doğrulaması için.</summary>
    public string VerificationToken { get; private set; } = string.Empty;

    public DateTime? VerifiedAt { get; private set; }

    public DateTime? LastCheckedAt { get; private set; }

    protected TenantDomain()
    {
    }

    public TenantDomain(Guid id, Guid tenantId, string hostname, string verificationToken) : base(id)
    {
        TenantId = tenantId;
        Hostname = hostname;
        VerificationToken = verificationToken;
        Status = TenantDomainStatus.Pending;
        IsPrimary = false;
    }

    public void SetPrimary(bool isPrimary)
    {
        IsPrimary = isPrimary;
    }

    public void RecordVerificationAttempt(bool success, DateTime checkedAt)
    {
        LastCheckedAt = checkedAt;

        if (success)
        {
            Status = TenantDomainStatus.Verified;
            VerifiedAt = checkedAt;
        }
        else if (Status == TenantDomainStatus.Verified)
        {
            Status = TenantDomainStatus.Failed;
        }
    }
}
