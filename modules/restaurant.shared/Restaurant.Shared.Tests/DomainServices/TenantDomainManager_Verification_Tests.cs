using System;
using System.Threading.Tasks;
using Restaurant.Shared.Enums;
using Restaurant.Shared.MultiTenancy;
using Restaurant.Shared.Tests.Fakes;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Shared.Tests.DomainServices;

/// <summary>bkz. REST-242 - TenantDomainManager.VerifyAsync/RecheckAllVerifiedAsync; FakeTenantDomainDnsVerifier gerçek DNS sorgusunun yerini alır.</summary>
public class TenantDomainManager_Verification_Tests : SharedIntegrationTestBase
{
    private readonly TenantDomainManager _manager;
    private readonly IRepository<TenantDomain, Guid> _repository;
    private readonly FakeTenantDomainDnsVerifier _dnsVerifier;

    public TenantDomainManager_Verification_Tests()
    {
        _manager = GetRequiredService<TenantDomainManager>();
        _repository = GetRequiredService<IRepository<TenantDomain, Guid>>();
        _dnsVerifier = (FakeTenantDomainDnsVerifier)GetRequiredService<ITenantDomainDnsVerifier>();
    }

    [Fact]
    public async Task VerifyAsync_Marks_Verified_When_Dns_Matches()
    {
        _dnsVerifier.ResultFactory = (_, _) => DnsVerificationResult.Success;
        Guid domainId = default;

        await WithUnitOfWorkAsync(async () =>
        {
            var domain = await _manager.CreateAsync(Guid.NewGuid(), $"verify-ok-{Guid.NewGuid():N}.example.com");
            domainId = domain.Id;
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var (domain, result) = await _manager.VerifyAsync(domainId);

            result.ShouldBe(DnsVerificationResult.Success);
            domain.Status.ShouldBe(TenantDomainStatus.Verified);
            domain.VerifiedAt.ShouldNotBeNull();
        });
    }

    [Theory]
    [InlineData(DnsVerificationResult.RecordNotFound)]
    [InlineData(DnsVerificationResult.ValueMismatch)]
    [InlineData(DnsVerificationResult.Timeout)]
    public async Task VerifyAsync_Stays_Pending_When_Dns_Does_Not_Match(DnsVerificationResult failureResult)
    {
        _dnsVerifier.ResultFactory = (_, _) => failureResult;
        Guid domainId = default;

        await WithUnitOfWorkAsync(async () =>
        {
            var domain = await _manager.CreateAsync(Guid.NewGuid(), $"verify-fail-{Guid.NewGuid():N}.example.com");
            domainId = domain.Id;
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var (domain, result) = await _manager.VerifyAsync(domainId);

            result.ShouldBe(failureResult);
            domain.Status.ShouldBe(TenantDomainStatus.Pending);
        });
    }

    [Fact]
    public async Task RecheckAllVerifiedAsync_Drops_A_Verified_Domain_To_Failed_When_Dns_No_Longer_Matches()
    {
        Guid domainId = default;

        _dnsVerifier.ResultFactory = (_, _) => DnsVerificationResult.Success;
        await WithUnitOfWorkAsync(async () =>
        {
            var domain = await _manager.CreateAsync(Guid.NewGuid(), $"recheck-{Guid.NewGuid():N}.example.com");
            domainId = domain.Id;
            await _manager.VerifyAsync(domainId);
        });

        _dnsVerifier.ResultFactory = (_, _) => DnsVerificationResult.RecordNotFound;
        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.RecheckAllVerifiedAsync();
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var domain = await _repository.GetAsync(domainId);
            domain.Status.ShouldBe(TenantDomainStatus.Failed);
        });
    }

    [Fact]
    public async Task RecheckAllVerifiedAsync_Does_Not_Touch_Pending_Or_Disabled_Domains()
    {
        Guid pendingId = default;

        _dnsVerifier.ResultFactory = (_, _) => DnsVerificationResult.RecordNotFound;
        await WithUnitOfWorkAsync(async () =>
        {
            var domain = await _manager.CreateAsync(Guid.NewGuid(), $"still-pending-{Guid.NewGuid():N}.example.com");
            pendingId = domain.Id;
        });

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.RecheckAllVerifiedAsync();
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var domain = await _repository.GetAsync(pendingId);
            domain.Status.ShouldBe(TenantDomainStatus.Pending);
            domain.LastCheckedAt.ShouldBeNull();
        });
    }
}
