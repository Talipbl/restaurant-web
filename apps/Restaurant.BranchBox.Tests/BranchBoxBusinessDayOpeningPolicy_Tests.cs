using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Restaurant.BranchBox.Cloud;
using Restaurant.Devices.Identity;
using Restaurant.Shared;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace Restaurant.BranchBox.Tests;

public sealed class BranchBoxBusinessDayOpeningPolicy_Tests
{
    [Fact]
    public async Task Revoked_Identity_Should_Block_New_Business_Day()
    {
        var organizationUnitId = Guid.NewGuid();
        var policy = CreatePolicy(organizationUnitId, revokedAt: DateTime.UtcNow);

        var exception = await Should.ThrowAsync<BusinessException>(
            () => policy.EnsureCanOpenAsync(organizationUnitId));

        exception.Code.ShouldBe(SharedErrorCodes.BusinessDayBranchBoxRevoked);
    }

    [Fact]
    public async Task Offline_But_Not_Revoked_Identity_Should_Allow_New_Business_Day()
    {
        var organizationUnitId = Guid.NewGuid();
        var policy = CreatePolicy(organizationUnitId, revokedAt: null);

        await policy.EnsureCanOpenAsync(organizationUnitId);
    }

    private static BranchBoxBusinessDayOpeningPolicy CreatePolicy(Guid organizationUnitId, DateTime? revokedAt)
    {
        var identity = new BranchBoxIdentity
        {
            BoxId = Guid.NewGuid(),
            TenantId = Guid.NewGuid(),
            OrganizationUnitId = organizationUnitId,
            Credential = "credential",
            ProvisionedAt = DateTime.UtcNow,
            RevokedAt = revokedAt
        };

        return new BranchBoxBusinessDayOpeningPolicy(
            new FixedIdentityStore(identity),
            Options.Create(new BranchBoxOptions
            {
                TenantId = identity.TenantId,
                OrganizationUnitId = organizationUnitId
            }),
            NullLogger<BranchBoxBusinessDayOpeningPolicy>.Instance);
    }

    private sealed class FixedIdentityStore : IBranchBoxIdentityStore
    {
        private readonly BranchBoxIdentity _identity;

        public FixedIdentityStore(BranchBoxIdentity identity) => _identity = identity;

        public Task<BranchBoxIdentity?> ReadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<BranchBoxIdentity?>(_identity);

        public Task SaveAsync(BranchBoxIdentity identity, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task MarkRevokedAsync(DateTime revokedAt, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}
