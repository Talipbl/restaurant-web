using Microsoft.EntityFrameworkCore;
using Volo.Abp.Data;
using Volo.Abp.Identity.EntityFrameworkCore;
using Volo.Abp.SettingManagement.EntityFrameworkCore;

namespace Restaurant.Shared.EntityFrameworkCore;

/// <summary>
/// Production'da bu context WebDbContext tarafından [ReplaceDbContext] ile değiştirilir
/// (WebDbContext kendi OnModelCreating'inde ConfigureIdentity/ConfigureSettingManagement'ı zaten
/// çağırıyor). Identity/SettingManagement şemaları burada da tanımlanıyor ki Shared modülü -
/// özellikle OrganizationUnitAppService/OrganizationUnitContextAppService, IIdentityUserRepository
/// ve ISettingManager'a bağımlı - host'a ihtiyaç duymadan (ör. modül testlerinde) bağımsız
/// çalışabilsin.
/// </summary>
[ConnectionStringName(SharedDbProperties.ConnectionStringName)]
public class SharedDbContext : OrganizationUnitFilteredDbContext<SharedDbContext>, ISharedDbContext
{
    /* Add DbSet for each Aggregate Root here. Example:
     * public DbSet<Question> Questions { get; set; }
     */

    public SharedDbContext(DbContextOptions<SharedDbContext> options)
        : base(options)
    {

    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.ConfigureShared();
        builder.ConfigureIdentity();
        builder.ConfigureSettingManagement();
    }
}
