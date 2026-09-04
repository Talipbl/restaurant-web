using Microsoft.EntityFrameworkCore;
using Restaurant.Order.Domain;
using Restaurant.Order.Entities;
using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore;

namespace Restaurant.Order.EntityFrameworkCore;

[ConnectionStringName(OrderDbProperties.ConnectionStringName)]
public interface IOrderDbContext : IEfCoreDbContext
{
    DbSet<Entities.Order> Orders { get; set; }

    DbSet<OrderOwnershipTransfer> OrderOwnershipTransfers { get; set; }

    DbSet<OrderSequence> OrderSequences { get; set; }

    DbSet<Table> Tables { get; set; }
}
