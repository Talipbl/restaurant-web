using Restaurant.Shared.Organizations;
using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Sync.Entities;

/// <summary>Tam tanım aynasının kutu tarafındaki atomik watermark'ı.</summary>
public class DefinitionSyncState : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
{
    public Guid? TenantId { get; set; }
    public Guid OrganizationUnitId { get; set; }
    public string? AppliedHash { get; private set; }
    public DateTime? LastSyncedVersion { get; private set; }
    public DateTime? LastAttemptAt { get; private set; }
    public DateTime? LastSuccessAt { get; private set; }
    public string? LastError { get; private set; }
    public int ConsecutiveFailureCount { get; private set; }

    /// <summary>
    /// Son başarılı turda kutunun çalıştırdığı yazılım sürümü. Sürüm değişince kanal bir kez
    /// tam eşitleme yapar: önceki sürümün tanımayıp atladığı veri yalnız tam veriyle gelir.
    /// </summary>
    public string? LastSyncedSoftwareVersion { get; private set; }

    protected DefinitionSyncState() { }

    public DefinitionSyncState(Guid id, Guid organizationUnitId) : base(id)
    {
        OrganizationUnitId = organizationUnitId;
    }

    /// <summary>Kutunun yazılım sürümü son başarılı turdakinden farklı mı (hiç kaydedilmemişse de farklıdır).</summary>
    public bool IsSoftwareVersionChanged(string? currentVersion) =>
        SyncSoftwareVersion.IsChanged(
            LastSyncedSoftwareVersion, currentVersion, DefinitionSyncStateConsts.MaxSoftwareVersionLength);

    public void RecordSoftwareVersion(string? currentVersion) =>
        LastSyncedSoftwareVersion = SyncSoftwareVersion.Normalize(
            currentVersion, DefinitionSyncStateConsts.MaxSoftwareVersionLength);

    public void RecordSuccess(DateTime now, DateTime version, string hash)
    {
        if (LastSyncedVersion.HasValue && version < LastSyncedVersion.Value)
        {
            throw new BusinessException(SyncErrorCodes.DefinitionVersionWentBackwards)
                .WithData("Current", LastSyncedVersion.Value)
                .WithData("Incoming", version);
        }

        AppliedHash = hash;
        LastSyncedVersion = version;
        LastAttemptAt = now;
        LastSuccessAt = now;
        LastError = null;
        ConsecutiveFailureCount = 0;
    }

    public void RecordUnchanged(DateTime now)
    {
        LastAttemptAt = now;
        LastSuccessAt = now;
        LastError = null;
        ConsecutiveFailureCount = 0;
    }

    /// <summary>
    /// Kanal kiracıda KAPALI: başarı değil (<see cref="LastSuccessAt"/> değişmez),
    /// ama aktivasyondan önce biriken hata temizlenir; yoksa kapalı kanal "arızalı" kalır.
    /// </summary>
    /// <returns>Temizlenecek bir hata vardı mı.</returns>
    public bool ClearFailure()
    {
        if (ConsecutiveFailureCount == 0 && LastError == null)
        {
            return false;
        }

        LastError = null;
        ConsecutiveFailureCount = 0;

        return true;
    }

    public void RecordFailure(DateTime now, string? error)
    {
        LastAttemptAt = now;
        LastError = error.IsNullOrWhiteSpace()
            ? null
            : error!.Substring(0, Math.Min(error.Length, DefinitionSyncStateConsts.MaxErrorLength));
        ConsecutiveFailureCount++;
    }

    public bool IsStale(DateTime now, TimeSpan threshold) =>
        !LastSuccessAt.HasValue || now - LastSuccessAt.Value > threshold;

    public TimeSpan? GetAge(DateTime now) =>
        LastSuccessAt.HasValue ? now - LastSuccessAt.Value : null;
}

public static class DefinitionSyncStateConsts
{
    public const int MaxErrorLength = 1024;
    public const int MaxHashLength = 64;
    public const int MaxSoftwareVersionLength = 64;
}
