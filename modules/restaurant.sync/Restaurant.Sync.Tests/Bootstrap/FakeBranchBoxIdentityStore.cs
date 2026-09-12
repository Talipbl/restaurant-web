using Restaurant.Devices.Identity;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Sync.Tests.Bootstrap;

/// <summary>
/// bkz. REST-319 Faz 6 - kutunun kalıcı kimliğinin test ikizi.
///
/// <para>
/// Test host'unda gerçek depo <c>UnprovisionedIdentityStore</c>'dur ve her zaman <c>null</c>
/// döner; orkestratör o durumda hiç çalışmaz. Aktarımın kendisini sınamak için provizyonlanmış
/// bir kutu gerekiyor.
/// </para>
/// </summary>
public sealed class FakeBranchBoxIdentityStore : IBranchBoxIdentityStore
{
    public BranchBoxIdentity? Identity { get; set; }

    /// <summary>Kaç kez yazıldı — aktivasyonun kalıcılaştığını ölçen testler bunu okur.</summary>
    public int SaveCount { get; private set; }

    public void Provision(Guid boxId, Guid organizationUnitId, bool activationPending = true)
    {
        Identity = new BranchBoxIdentity
        {
            BoxId = boxId,
            TenantId = Guid.Empty,
            OrganizationUnitId = organizationUnitId,
            Credential = "test-credential",
            ProvisionedAt = DateTime.UtcNow,
            ActivationPending = activationPending
        };
    }

    public void Reset()
    {
        Identity = null;
        SaveCount = 0;
    }

    public Task<BranchBoxIdentity?> ReadAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Identity);

    public Task SaveAsync(BranchBoxIdentity identity, CancellationToken cancellationToken = default)
    {
        Identity = identity;
        SaveCount++;

        return Task.CompletedTask;
    }

    public Task MarkRevokedAsync(DateTime revokedAt, CancellationToken cancellationToken = default)
    {
        if (Identity != null)
        {
            Identity = new BranchBoxIdentity
            {
                BoxId = Identity.BoxId,
                TenantId = Identity.TenantId,
                OrganizationUnitId = Identity.OrganizationUnitId,
                Credential = Identity.Credential,
                ProvisionedAt = Identity.ProvisionedAt,
                RevokedAt = revokedAt,
                ActivationPending = Identity.ActivationPending
            };
        }

        return Task.CompletedTask;
    }
}
