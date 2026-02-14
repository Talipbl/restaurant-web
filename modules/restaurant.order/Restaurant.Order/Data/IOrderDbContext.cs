using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore;

namespace Restaurant.Order.Data;

[ConnectionStringName(OrderDbProperties.ConnectionStringName)]
public interface IOrderDbContext : IEfCoreDbContext
{
    /* Add DbSet for each Aggregate Root here. Example:
     * DbSet<Question> Questions { get; }
     */
}
