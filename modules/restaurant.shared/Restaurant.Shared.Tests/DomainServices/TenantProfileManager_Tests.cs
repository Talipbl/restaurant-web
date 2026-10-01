using System;
using System.Threading.Tasks;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Onboarding;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Restaurant.Shared.Tests.DomainServices;

/// <summary>bkz. REST-271 - profil kaydının oluşturulması, kiracı izolasyonu ve silinmesi.</summary>
public class TenantProfileManager_Tests : SharedIntegrationTestBase
{
    private readonly TenantProfileManager _manager;
    private readonly IRepository<TenantProfile, Guid> _repository;
    private readonly ICurrentTenant _currentTenant;

    public TenantProfileManager_Tests()
    {
        _manager = GetRequiredService<TenantProfileManager>();
        _repository = GetRequiredService<IRepository<TenantProfile, Guid>>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    [Fact]
    public async Task GetOrCreateAsync_Should_Create_The_Profile_On_First_Access()
    {
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(tenantId))
            {
                var profile = await _manager.GetOrCreateAsync();

                profile.TenantId.ShouldBe(tenantId);
                profile.CompletionPercentage.ShouldBe(0);
            }
        });
    }

    [Fact]
    public async Task GetOrCreateAsync_Should_Return_The_Same_Profile_On_Subsequent_Calls()
    {
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(tenantId))
            {
                var first = await _manager.GetOrCreateAsync();
                var second = await _manager.GetOrCreateAsync();

                second.Id.ShouldBe(first.Id);
            }
        });
    }

    [Fact]
    public async Task FindForCurrentTenantAsync_Should_Return_Null_When_There_Is_No_Profile_Yet()
    {
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(tenantId))
            {
                (await _manager.FindForCurrentTenantAsync()).ShouldBeNull();
            }
        });
    }

    [Fact]
    public async Task GetOrCreateAsync_Should_Require_A_Tenant_Context()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(null))
            {
                var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
                {
                    await _manager.GetOrCreateAsync();
                });

                exception.Code.ShouldBe(SharedErrorCodes.TenantProfileTenantRequired);
            }
        });
    }

    /// <summary>Asıl güvenlik iddiası: bir kiracı diğerinin profilini göremez.</summary>
    [Fact]
    public async Task A_Tenant_Should_Not_See_Another_Tenants_Profile()
    {
        var tenantId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(tenantId))
            {
                var profile = await _manager.GetOrCreateAsync();
                profile.SetContact("Ayşe Yılmaz", null, "ayse@example.com", "05321112233");
                await _repository.UpdateAsync(profile, autoSave: true);
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(otherTenantId))
            {
                // Kendi profili yok...
                (await _manager.FindForCurrentTenantAsync()).ShouldBeNull();

                // ...ve repository üzerinden de diğerininkine ulaşamıyor.
                (await _repository.GetListAsync()).ShouldBeEmpty();
            }
        });
    }

    /// <summary>
    /// Host bağlamında (CurrentTenant = null) IMultiTenant filtresi kiracı satırlarını gizler;
    /// manager bunu CurrentTenant.Change ile aşmalı - yoksa host admin hiçbir profili göremez.
    /// </summary>
    [Fact]
    public async Task FindForTenantAsync_Should_Reach_The_Profile_From_The_Host_Context()
    {
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(tenantId))
            {
                await _manager.GetOrCreateAsync();
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(null))
            {
                var profile = await _manager.FindForTenantAsync(tenantId);

                profile.ShouldNotBeNull();
                profile.TenantId.ShouldBe(tenantId);
            }
        });
    }

    /// <summary>
    /// Silme KVKK gerekçeli olduğu için kayıt gerçekten gitmeli - soft delete ile gizlenmesi
    /// yetmez, kişisel veri veritabanında durmaya devam ederdi.
    /// </summary>
    [Fact]
    public async Task DeleteForTenantAsync_Should_Remove_The_Profile_Permanently()
    {
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(tenantId))
            {
                var profile = await _manager.GetOrCreateAsync();
                profile.SetContact("Ayşe Yılmaz", null, "ayse@example.com", "05321112233");
                await _repository.UpdateAsync(profile, autoSave: true);
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(null))
            {
                await _manager.DeleteForTenantAsync(tenantId);
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(tenantId))
            {
                (await _manager.FindForCurrentTenantAsync()).ShouldBeNull();
            }
        });
    }

    [Fact]
    public async Task DeleteForTenantAsync_Should_Be_Safe_When_There_Is_No_Profile()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(null))
            {
                await _manager.DeleteForTenantAsync(Guid.NewGuid());
            }
        });
    }

    /// <summary>Owned type olarak eşlenen adreslerin gerçekten kalıcı olduğunu doğrular.</summary>
    [Fact]
    public async Task Addresses_Should_Round_Trip_Through_The_Database()
    {
        var tenantId = Guid.NewGuid();
        var businessAddress = new Address("Türkiye", "İstanbul", "Kadıköy", "Bahariye Cad. No:1", "34710");

        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(tenantId))
            {
                var profile = await _manager.GetOrCreateAsync();
                profile.SetBusinessAddress(businessAddress);
                profile.SetBusiness(BusinessType.Restaurant, TenantServiceTypes.DineIn, 80, 1, EmployeeRange.SixToTen);
                await _repository.UpdateAsync(profile, autoSave: true);
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(tenantId))
            {
                var profile = await _manager.FindForCurrentTenantAsync();

                profile.ShouldNotBeNull();
                profile.BusinessAddress.City.ShouldBe("İstanbul");
                profile.BusinessAddress.District.ShouldBe("Kadıköy");
                profile.BusinessAddress.Line.ShouldBe("Bahariye Cad. No:1");
                profile.BusinessAddress.PostalCode.ShouldBe("34710");
                profile.BusinessAddress.Country.ShouldBe("Türkiye");
                profile.BusinessAddress.ShouldBe(businessAddress);
                profile.BillingAddress.IsEmpty.ShouldBeTrue();
                profile.EffectiveBillingAddress.ShouldBe(businessAddress);
                profile.ServiceTypes.ShouldBe(TenantServiceTypes.DineIn);
            }
        });
    }
}
