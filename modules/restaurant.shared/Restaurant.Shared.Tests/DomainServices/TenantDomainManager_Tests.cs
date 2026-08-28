using System;
using System.Threading.Tasks;
using Restaurant.Shared.EntityFrameworkCore;
using Restaurant.Shared.Enums;
using Restaurant.Shared.MultiTenancy;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Shared.Tests.DomainServices;

/// <summary>bkz. REST-239 - TenantDomain oluşturma/silme/birincil yapma akışları.</summary>
public class TenantDomainManager_Tests : SharedIntegrationTestBase
{
    private readonly TenantDomainManager _manager;
    private readonly IRepository<TenantDomain, Guid> _repository;
    private readonly SharedDbContext _dbContext;

    public TenantDomainManager_Tests()
    {
        _manager = GetRequiredService<TenantDomainManager>();
        _repository = GetRequiredService<IRepository<TenantDomain, Guid>>();
        _dbContext = GetRequiredService<SharedDbContext>();
    }

    [Fact]
    public async Task CreateAsync_Should_Normalize_Hostname_And_Start_As_Pending()
    {
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            var domain = await _manager.CreateAsync(tenantId, "https://Siparis.YildizRestoran.com/menu");

            domain.Hostname.ShouldBe("siparis.yildizrestoran.com");
            domain.Status.ShouldBe(TenantDomainStatus.Pending);
            domain.IsPrimary.ShouldBeFalse();
            domain.VerificationToken.ShouldNotBeNullOrEmpty();
        });
    }

    [Fact]
    public async Task CreateAsync_Should_Reject_Duplicate_Hostname()
    {
        var hostname = $"duplicate-{Guid.NewGuid():N}.example.com";

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.CreateAsync(Guid.NewGuid(), hostname);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _manager.CreateAsync(Guid.NewGuid(), hostname);
            });

            exception.Code.ShouldBe(SharedErrorCodes.TenantDomainDuplicateHostname);
        });
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task CreateAsync_Should_Reject_Invalid_Hostname(string invalidHostname)
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _manager.CreateAsync(Guid.NewGuid(), invalidHostname);
            });

            exception.Code.ShouldBe(SharedErrorCodes.TenantDomainInvalidHostname);
        });
    }

    [Fact]
    public async Task DeleteAsync_Should_Remove_The_Record()
    {
        Guid domainId = default;

        await WithUnitOfWorkAsync(async () =>
        {
            var domain = await _manager.CreateAsync(Guid.NewGuid(), $"to-delete-{Guid.NewGuid():N}.example.com");
            domainId = domain.Id;
        });

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.DeleteAsync(domainId);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var found = await _repository.FindAsync(domainId);
            found.ShouldBeNull();
        });
    }

    [Fact]
    public async Task DeleteAsync_Should_Throw_NotFound_For_Unknown_Id()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _manager.DeleteAsync(Guid.NewGuid());
            });

            exception.Code.ShouldBe(SharedErrorCodes.TenantDomainNotFound);
        });
    }

    [Fact]
    public async Task SetPrimaryAsync_Should_Unset_The_Previous_Primary_For_The_Same_Tenant()
    {
        var tenantId = Guid.NewGuid();
        Guid firstId = default, secondId = default;

        await WithUnitOfWorkAsync(async () =>
        {
            var first = await _manager.CreateAsync(tenantId, $"first-{Guid.NewGuid():N}.example.com");
            var second = await _manager.CreateAsync(tenantId, $"second-{Guid.NewGuid():N}.example.com");
            firstId = first.Id;
            secondId = second.Id;

            await _manager.SetPrimaryAsync(firstId);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.SetPrimaryAsync(secondId);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            (await _repository.GetAsync(firstId)).IsPrimary.ShouldBeFalse();
            (await _repository.GetAsync(secondId)).IsPrimary.ShouldBeTrue();
        });
    }

    [Fact]
    public async Task DeleteAllForTenantAsync_Should_Remove_Every_Domain_Of_The_Tenant_Only()
    {
        var tenantIdA = Guid.NewGuid();
        var tenantIdB = Guid.NewGuid();
        Guid tenantBDomainId = default;

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.CreateAsync(tenantIdA, $"a1-{Guid.NewGuid():N}.example.com");
            await _manager.CreateAsync(tenantIdA, $"a2-{Guid.NewGuid():N}.example.com");
            var bDomain = await _manager.CreateAsync(tenantIdB, $"b1-{Guid.NewGuid():N}.example.com");
            tenantBDomainId = bDomain.Id;
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var deletedCount = await _manager.DeleteAllForTenantAsync(tenantIdA);
            deletedCount.ShouldBe(2);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            (await _manager.GetListAsync(tenantIdA)).ShouldBeEmpty();
            (await _repository.FindAsync(tenantBDomainId)).ShouldNotBeNull();
        });
    }

    [Fact]
    public async Task GetPrimaryVerifiedHostnameAsync_Returns_Null_When_No_Primary_Verified_Domain_Exists()
    {
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            // Pending kalan bir kayıt var ama birincil/doğrulanmış değil.
            await _manager.CreateAsync(tenantId, $"pending-{Guid.NewGuid():N}.example.com");

            (await _manager.GetPrimaryVerifiedHostnameAsync(tenantId)).ShouldBeNull();
        });
    }

    [Fact]
    public async Task GetPrimaryVerifiedHostnameAsync_Returns_Hostname_Only_When_Primary_And_Verified()
    {
        var tenantId = Guid.NewGuid();
        Guid domainId = default;

        await WithUnitOfWorkAsync(async () =>
        {
            var domain = await _manager.CreateAsync(tenantId, $"canonical-{Guid.NewGuid():N}.example.com");
            domainId = domain.Id;
            await _manager.SetPrimaryAsync(domainId);
        });

        // Birincil ama henüz doğrulanmamış - hâlâ null dönmeli.
        await WithUnitOfWorkAsync(async () =>
        {
            (await _manager.GetPrimaryVerifiedHostnameAsync(tenantId)).ShouldBeNull();
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var domain = await _dbContext.TenantDomains.FindAsync(domainId);
            _dbContext.Entry(domain!).Property("Status").CurrentValue = TenantDomainStatus.Verified;
            await _dbContext.SaveChangesAsync();
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var hostname = await _manager.GetPrimaryVerifiedHostnameAsync(tenantId);
            hostname.ShouldNotBeNull();
            hostname.ShouldStartWith("canonical-");
        });
    }
}
