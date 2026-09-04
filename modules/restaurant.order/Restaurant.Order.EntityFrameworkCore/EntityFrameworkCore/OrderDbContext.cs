using Microsoft.EntityFrameworkCore;
using Restaurant.Order.Domain;
using Restaurant.Order.Entities;
using Restaurant.Shared.EntityFrameworkCore;
using Volo.Abp.Data;

namespace Restaurant.Order.EntityFrameworkCore;

[ConnectionStringName(OrderDbProperties.ConnectionStringName)]
public class OrderDbContext : OrganizationUnitFilteredDbContext<OrderDbContext>, IOrderDbContext
{
    public DbSet<Entities.Order> Orders { get; set; }

    public DbSet<OrderOwnershipTransfer> OrderOwnershipTransfers { get; set; }

    public DbSet<OrderSequence> OrderSequences { get; set; }

    public DbSet<Table> Tables { get; set; }

    public OrderDbContext(DbContextOptions<OrderDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.ConfigureOrder();
    }
}
