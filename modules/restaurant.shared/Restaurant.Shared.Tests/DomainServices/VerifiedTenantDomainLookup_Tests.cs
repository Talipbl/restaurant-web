using System;
using System.Threading.Tasks;
using Restaurant.Shared.Enums;
using Restaurant.Shared.EntityFrameworkCore;
using Restaurant.Shared.MultiTenancy;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Shared.Tests.DomainServices;

/// <summary>bkz. REST-241 - hostname → kiracı önbelleği: yalnızca Verified kayıtlar çözülür, negatif sonuçlar da önbelleklenir.</summary>
public class VerifiedTenantDomainLookup_Tests : SharedIntegrationTestBase
{
    private readonly VerifiedTenantDomainLookup _lookup;
    private readonly TenantDomainManager _manager;
    private readonly IRepository<TenantDomain, Guid> _repository;
    private readonly SharedDbContext _dbContext;

    public VerifiedTenantDomainLookup_Tests()
    {
        _lookup = GetRequiredService<VerifiedTenantDomainLookup>();
        _manager = GetRequiredService<TenantDomainManager>();
        _repository = GetRequiredService<IRepository<TenantDomain, Guid>>();
        _dbContext = GetRequiredService<SharedDbContext>();
    }

    [Fact]
    public async Task FindTenantIdAsync_Returns_Null_For_Unknown_Hostname()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var result = await _lookup.FindTenantIdAsync($"unknown-{Guid.NewGuid():N}.example.com");

            result.ShouldBeNull();
        });
    }

    [Fact]
    public async Task FindTenantIdAsync_Returns_Null_For_A_Pending_Not_Yet_Verified_Domain()
    {
        var hostname = $"pending-{Guid.NewGuid():N}.example.com";

        await WithUnitOfWorkAsync(async () =>
        {
            var domain = await _manager.CreateAsync(Guid.NewGuid(), hostname);
            domain.Status.ShouldBe(TenantDomainStatus.Pending);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var result = await _lookup.FindTenantIdAsync(hostname);

            result.ShouldBeNull();
        });
    }

    [Fact]
    public async Task FindTenantIdAsync_Returns_TenantId_For_A_Verified_Domain()
    {
        var hostname = $"verified-{Guid.NewGuid():N}.example.com";
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            var domain = await _manager.CreateAsync(tenantId, hostname);
            await MarkVerifiedForTestAsync(domain.Id);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var result = await _lookup.FindTenantIdAsync(hostname);

            result.ShouldBe(tenantId);
        });
    }

    [Fact]
    public async Task FindTenantIdAsync_Uses_Cached_Result_Until_Invalidated()
    {
        var hostname = $"cached-{Guid.NewGuid():N}.example.com";
        var tenantId = Guid.NewGuid();
        Guid domainId = default;

        await WithUnitOfWorkAsync(async () =>
        {
            var domain = await _manager.CreateAsync(tenantId, hostname);
            domainId = domain.Id;
            await MarkVerifiedForTestAsync(domain.Id);
        });

        // İlk çağrı önbelleğe yazar.
        await WithUnitOfWorkAsync(async () =>
        {
            (await _lookup.FindTenantIdAsync(hostname)).ShouldBe(tenantId);
        });

        // DB'den silinse bile önbellek hâlâ eski sonucu döndürür (invalidate edilmeden).
        await WithUnitOfWorkAsync(async () =>
        {
            var domain = await _repository.GetAsync(domainId);
            await _repository.DeleteAsync(domain, autoSave: true);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            (await _lookup.FindTenantIdAsync(hostname)).ShouldBe(tenantId);
        });

        // Invalidate sonrası artık DB'nin güncel (boş) hâlini yansıtır.
        await WithUnitOfWorkAsync(async () =>
        {
            await _lookup.InvalidateAsync(hostname);
            (await _lookup.FindTenantIdAsync(hostname)).ShouldBeNull();
        });
    }

    [Fact]
    public async Task DeleteAsync_Invalidates_The_Cache_Immediately()
    {
        var hostname = $"delete-invalidate-{Guid.NewGuid():N}.example.com";
        var tenantId = Guid.NewGuid();
        Guid domainId = default;

        await WithUnitOfWorkAsync(async () =>
        {
            var domain = await _manager.CreateAsync(tenantId, hostname);
            domainId = domain.Id;
            await MarkVerifiedForTestAsync(domain.Id);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            (await _lookup.FindTenantIdAsync(hostname)).ShouldBe(tenantId);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.DeleteAsync(domainId);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            (await _lookup.FindTenantIdAsync(hostname)).ShouldBeNull();
        });
    }

    /// <summary>
    /// REST-242 (DNS doğrulama) henüz Pending → Verified geçiş metodunu eklemedi; testte durumu
    /// doğrudan EF Core change tracker üzerinden değiştiriyoruz.
    /// </summary>
    private async Task MarkVerifiedForTestAsync(Guid domainId)
    {
        var domain = await _dbContext.TenantDomains.FindAsync(domainId);
        _dbContext.Entry(domain!).Property("Status").CurrentValue = TenantDomainStatus.Verified;
        await _dbContext.SaveChangesAsync();
    }
}
