using System;
using System.Linq;
using System.Threading.Tasks;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Permissions;
using Restaurant.Shared.Services;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Restaurant.Shared.Tests.ApplicationServices;

/// <summary>bkz. REST-272 - işletme profilinin okuma/yazma yüzeyi.</summary>
public class TenantProfileAppService_Tests : SharedIntegrationTestBase
{
    private readonly ITenantProfileAppService _appService;
    private readonly ICurrentTenant _currentTenant;
    private readonly IPermissionDefinitionManager _permissionDefinitionManager;

    public TenantProfileAppService_Tests()
    {
        _appService = GetRequiredService<ITenantProfileAppService>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
        _permissionDefinitionManager = GetRequiredService<IPermissionDefinitionManager>();
    }

    private static UpdateTenantProfileContactDto Contact() => new()
    {
        FullName = "Ayşe Yılmaz",
        Title = "İşletme Müdürü",
        Email = "ayse@example.com",
        Phone = "0532 111 22 33"
    };

    private static UpdateTenantProfileCompanyDto Company() => new()
    {
        LegalName = "Yıldız Restoran A.Ş.",
        LegalEntityType = LegalEntityType.JointStockCompany,
        TaxOffice = "Kadıköy",
        TaxNumber = "4840847211",
        BusinessAddress = new AddressDto
        {
            Country = "Türkiye",
            City = "İstanbul",
            District = "Kadıköy",
            Line = "Bahariye Cad. No:1",
            PostalCode = "34710"
        }
    };

    [Fact]
    public async Task GetAsync_Should_Return_An_Empty_Profile_When_Nothing_Was_Saved_Yet()
    {
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(tenantId))
            {
                var profile = await _appService.GetAsync();

                profile.TenantId.ShouldBe(tenantId);
                profile.CompletionPercentage.ShouldBe(0);
                profile.ContactFullName.ShouldBeNull();
                profile.BusinessAddress.ShouldNotBeNull();
            }
        });
    }

    /// <summary>Okuma yan etki üretmemeli: sadece GetAsync çağırmak kayıt oluşturmamalı.</summary>
    [Fact]
    public async Task GetAsync_Should_Not_Create_A_Record()
    {
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(tenantId))
            {
                var profile = await _appService.GetAsync();
                profile.Id.ShouldBe(Guid.Empty);
            }
        });
    }

    [Fact]
    public async Task UpdateContactAsync_Should_Create_The_Record_And_Normalize_The_Phone()
    {
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(tenantId))
            {
                var profile = await _appService.UpdateContactAsync(Contact());

                profile.Id.ShouldNotBe(Guid.Empty);
                profile.ContactPhone.ShouldBe("+905321112233");
                profile.IsContactComplete.ShouldBeTrue();
                profile.CompletionPercentage.ShouldBe(20);
            }
        });
    }

    /// <summary>REST-272 kabul kriteri: bölüm bazlı update'ler diğer bölümleri sıfırlamamalı.</summary>
    [Fact]
    public async Task Section_Updates_Should_Not_Reset_Other_Sections()
    {
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(tenantId))
            {
                await _appService.UpdateContactAsync(Contact());
                await _appService.UpdateCompanyAsync(Company());
                await _appService.UpdateBusinessAsync(new UpdateTenantProfileBusinessDto
                {
                    BusinessType = BusinessType.Restaurant,
                    ServiceTypes = TenantServiceTypes.DineIn | TenantServiceTypes.Delivery,
                    SeatCapacity = 80
                });
                await _appService.UpdateChannelsAsync(new UpdateTenantProfileChannelsDto
                {
                    Website = "https://yildizrestoran.com",
                    InstagramHandle = "@yildizrestoran"
                });

                var profile = await _appService.UpdateBillingAsync(new UpdateTenantProfileBillingDto
                {
                    BillingEmail = "fatura@example.com",
                    IsEInvoiceTaxpayer = true
                });

                // Beş bölümün tamamı hâlâ yerinde.
                profile.ContactFullName.ShouldBe("Ayşe Yılmaz");
                profile.LegalName.ShouldBe("Yıldız Restoran A.Ş.");
                profile.TaxNumber.ShouldBe("4840847211");
                profile.BusinessAddress.City.ShouldBe("İstanbul");
                profile.BusinessType.ShouldBe(BusinessType.Restaurant);
                profile.InstagramHandle.ShouldBe("yildizrestoran");
                profile.BillingEmail.ShouldBe("fatura@example.com");
                profile.CompletionPercentage.ShouldBe(100);
            }
        });
    }

    /// <summary>Firma bölümü adres göndermezse mevcut işletme adresi korunmalı.</summary>
    [Fact]
    public async Task UpdateCompanyAsync_Should_Keep_The_Existing_Address_When_None_Is_Sent()
    {
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(tenantId))
            {
                await _appService.UpdateCompanyAsync(Company());

                var profile = await _appService.UpdateCompanyAsync(new UpdateTenantProfileCompanyDto
                {
                    LegalName = "Yıldız Restoran Limited",
                    LegalEntityType = LegalEntityType.LimitedCompany,
                    TaxOffice = "Kadıköy",
                    TaxNumber = "4840847211",
                    BusinessAddress = null
                });

                profile.LegalName.ShouldBe("Yıldız Restoran Limited");
                profile.BusinessAddress.City.ShouldBe("İstanbul");
            }
        });
    }

    [Fact]
    public async Task UpdateContactAsync_Should_Surface_Validation_Errors()
    {
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(tenantId))
            {
                var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
                {
                    await _appService.UpdateContactAsync(new UpdateTenantProfileContactDto
                    {
                        FullName = "Ayşe Yılmaz",
                        Email = "not-an-email",
                        Phone = "05321112233"
                    });
                });

                exception.Code.ShouldBe(SharedErrorCodes.TenantProfileInvalidContactEmail);
            }
        });
    }

    [Fact]
    public async Task A_Tenant_Should_Only_See_Its_Own_Profile()
    {
        var tenantId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(tenantId))
            {
                await _appService.UpdateContactAsync(Contact());
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(otherTenantId))
            {
                var profile = await _appService.GetAsync();

                profile.ContactFullName.ShouldBeNull();
                profile.CompletionPercentage.ShouldBe(0);
            }
        });
    }

    [Fact]
    public async Task GetForTenantAsync_Should_Reach_A_Tenants_Profile_From_The_Host_Context()
    {
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(tenantId))
            {
                await _appService.UpdateContactAsync(Contact());
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(null))
            {
                var profile = await _appService.GetForTenantAsync(tenantId);

                profile.ContactFullName.ShouldBe("Ayşe Yılmaz");
            }
        });
    }

    [Fact]
    public async Task GetListAsync_Should_Return_Profiles_Across_Tenants_From_The_Host_Context()
    {
        var tenantId = Guid.NewGuid();
        var marker = "Liste" + Guid.NewGuid().ToString("N")[..8];

        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(tenantId))
            {
                var contact = Contact();
                contact.FullName = marker;
                await _appService.UpdateContactAsync(contact);
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(null))
            {
                var result = await _appService.GetListAsync(new GetTenantProfileListInput
                {
                    Filter = marker,
                    MaxResultCount = 10
                });

                result.TotalCount.ShouldBe(1);
                result.Items.Single().TenantId.ShouldBe(tenantId);
                result.Items.Single().ContactFullName.ShouldBe(marker);
            }
        });
    }

    /// <summary>
    /// REST-272 kabul kriteri: "profili eksik kiracılar" filtresi. Filtre veritabanında
    /// çalışıyor (bkz. TenantProfileCompleteness), bellekte değil.
    /// </summary>
    [Fact]
    public async Task GetListAsync_Should_Support_The_Incomplete_Filter()
    {
        var incompleteTenantId = Guid.NewGuid();
        var completeTenantId = Guid.NewGuid();
        var marker = "Eksik" + Guid.NewGuid().ToString("N")[..8];

        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(incompleteTenantId))
            {
                var contact = Contact();
                contact.FullName = marker + "Yarim";
                await _appService.UpdateContactAsync(contact);
            }

            using (_currentTenant.Change(completeTenantId))
            {
                var contact = Contact();
                contact.FullName = marker + "Tam";
                await _appService.UpdateContactAsync(contact);
                await _appService.UpdateCompanyAsync(Company());
                await _appService.UpdateBusinessAsync(new UpdateTenantProfileBusinessDto
                {
                    BusinessType = BusinessType.Restaurant,
                    ServiceTypes = TenantServiceTypes.DineIn
                });
                await _appService.UpdateBillingAsync(new UpdateTenantProfileBillingDto
                {
                    BillingEmail = "fatura@example.com"
                });
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(null))
            {
                var incomplete = await _appService.GetListAsync(new GetTenantProfileListInput
                {
                    Filter = marker,
                    OnlyIncomplete = true,
                    MaxResultCount = 10
                });

                incomplete.Items.Select(x => x.TenantId).ShouldContain(incompleteTenantId);
                incomplete.Items.Select(x => x.TenantId).ShouldNotContain(completeTenantId);

                var all = await _appService.GetListAsync(new GetTenantProfileListInput
                {
                    Filter = marker,
                    MaxResultCount = 10
                });

                all.TotalCount.ShouldBe(2);
            }
        });
    }

    /// <summary>
    /// Testler AddAlwaysAllowAuthorization kullandığı için [Authorize] çalışmıyor; asıl garanti
    /// iznin TANIMINDA. ViewAll host tarafına kapatılırsa bir kiracı diğer kiracıların yetkili
    /// kişi bilgilerini okuyabilirdi - bu test o bayrağın bekçisi.
    /// </summary>
    [Fact]
    public async Task ViewAll_Permission_Should_Never_Be_Grantable_To_A_Tenant()
    {
        var permission = await _permissionDefinitionManager.GetAsync(SharedPermissions.TenantProfiles.ViewAll);

        permission.MultiTenancySide.ShouldBe(MultiTenancySides.Host);
    }

    [Theory]
    [InlineData(SharedPermissions.TenantProfiles.Default)]
    [InlineData(SharedPermissions.TenantProfiles.Manage)]
    public async Task Tenant_Side_Permissions_Should_Be_Tenant_Scoped(string permissionName)
    {
        var permission = await _permissionDefinitionManager.GetAsync(permissionName);

        permission.MultiTenancySide.ShouldBe(MultiTenancySides.Tenant);
    }
}
