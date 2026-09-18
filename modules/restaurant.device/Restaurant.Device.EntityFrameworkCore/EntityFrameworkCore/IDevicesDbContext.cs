using Microsoft.EntityFrameworkCore;
using Restaurant.Devices.Entities;
using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore;

namespace Restaurant.Devices.EntityFrameworkCore;

[ConnectionStringName(DevicesDbProperties.ConnectionStringName)]
public interface IDevicesDbContext : IEfCoreDbContext
{
    DbSet<BranchBox> BranchBoxes { get; }

    DbSet<BranchBoxEnrollmentToken> BranchBoxEnrollmentTokens { get; }

    DbSet<BranchBoxLifecycleAuditLog> BranchBoxLifecycleAuditLogs { get; }

    DbSet<BranchBoxChannelHealth> BranchBoxChannelHealths { get; }

    DbSet<BranchBoxChannelHealthHistory> BranchBoxChannelHealthHistories { get; }

    DbSet<HardwareTerminal> HardwareTerminals { get; }

    DbSet<Device> Devices { get; }

    DbSet<DeviceCommand> DeviceCommands { get; }
}
