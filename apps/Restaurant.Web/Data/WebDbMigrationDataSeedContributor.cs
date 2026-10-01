using Microsoft.AspNetCore.Identity;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Identity;
using IdentityUser = Volo.Abp.Identity.IdentityUser;

namespace Restaurant.Web.Data;

//public class WebDbMigrationDataSeedContributor : IDataSeedContributor, ITransientDependency
//{
//    private readonly IdentityUserManager _userManager;
//    private readonly IIdentityRoleRepository _roleRepository;
//    private readonly ILogger<WebDbMigrationDataSeedContributor> _logger;

//    public WebDbMigrationDataSeedContributor(
//        IdentityUserManager userManager,
//        IIdentityRoleRepository roleRepository,
//        ILogger<WebDbMigrationDataSeedContributor> logger)
//    {
//        _userManager = userManager;
//        _roleRepository = roleRepository;
//        _logger = logger;
//    }

//    public async Task SeedAsync(DataSeedContext context)
//    {
//        await SeedAdminData(context);
//    }

//    private async Task<bool> SeedAdminData(DataSeedContext context)
//    {
//        const string adminUserName = "admin";
//        const string adminEmail = "admin@abp.io";
//        const string adminPassword = "1q2w3E*";

//        var existing = await _userManager.FindByNameAsync(adminUserName);
//        if (existing != null)
//        {
//            return false;
//        }

//        var admin = new IdentityUser(Guid.NewGuid(), adminUserName, adminEmail, tenantId: context?.TenantId);
//        admin.Name = "admin";
//        admin.SetEmailConfirmed(true);

//        (await _userManager.CreateAsync(admin, adminPassword)).CheckErrors();

//        var adminRole = await _roleRepository.FindByNormalizedNameAsync("ADMIN");
//        if (adminRole != null)
//        {
//            (await _userManager.AddToRoleAsync(admin, adminRole.Name)).CheckErrors();
//        }

//        _logger.LogInformation("Seeded default admin user: {UserName}", adminUserName);
//        return true;
//    }
//}
