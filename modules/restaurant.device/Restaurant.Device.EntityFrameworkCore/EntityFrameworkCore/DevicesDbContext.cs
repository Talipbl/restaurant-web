using Microsoft.EntityFrameworkCore;
using Restaurant.Devices.Entities;
using Restaurant.Shared.EntityFrameworkCore;
using Volo.Abp.Data;

namespace Restaurant.Devices.EntityFrameworkCore;

/// <summary>
/// Production'da bu context WebDbContext tarafından [ReplaceDbContext] ile değiştirilir; ayrı
/// varlığının sebebi modülün host'a ihtiyaç duymadan (ör. modül testlerinde) çalışabilmesi.
/// Cihaz varlıkları IMultiOrganizationUnit olduğu için şube filtreli taban kullanılıyor.
/// </summary>
[ConnectionStringName(DevicesDbProperties.ConnectionStringName)]
public class DevicesDbContext : OrganizationUnitFilteredDbContext<DevicesDbContext>, IDevicesDbContext
{
    public DbSet<BranchBox> BranchBoxes { get; set; }

    public DbSet<BranchBoxEnrollmentToken> BranchBoxEnrollmentTokens { get; set; }

    public DbSet<BranchBoxLifecycleAuditLog> BranchBoxLifecycleAuditLogs { get; set; }

    public DbSet<BranchBoxChannelHealth> BranchBoxChannelHealths { get; set; }

    public DbSet<BranchBoxChannelHealthHistory> BranchBoxChannelHealthHistories { get; set; }

    public DbSet<BranchBoxRelease> BranchBoxReleases { get; set; }

    public DbSet<BranchBoxRolloutPlan> BranchBoxRolloutPlans { get; set; }

    public DbSet<BranchBoxDesiredState> BranchBoxDesiredStates { get; set; }

    public DbSet<BranchBoxRolloutAuditLog> BranchBoxRolloutAuditLogs { get; set; }

    public DbSet<BranchBoxLanCertificate> BranchBoxLanCertificates { get; set; }

    public DbSet<HardwareTerminal> HardwareTerminals { get; set; }

    public DbSet<Device> Devices { get; set; }

    public DbSet<DeviceCommand> DeviceCommands { get; set; }

    public DevicesDbContext(DbContextOptions<DevicesDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.ConfigureDevices();
    }
}
