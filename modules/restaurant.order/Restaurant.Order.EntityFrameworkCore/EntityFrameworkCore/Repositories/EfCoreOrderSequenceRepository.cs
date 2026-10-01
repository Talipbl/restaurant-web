using Microsoft.EntityFrameworkCore;
using Restaurant.Order.Entities;
using Restaurant.Order.Repositories;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace Restaurant.Order.EntityFrameworkCore.Repositories
{
    public class EfCoreOrderSequenceRepository
        : EfCoreRepository<OrderDbContext, OrderSequence, Guid>, IOrderSequenceRepository
    {
        public EfCoreOrderSequenceRepository(IDbContextProvider<OrderDbContext> dbContextProvider)
            : base(dbContextProvider)
        {
        }

        public async Task<OrderSequence> GetOrCreateAsync(
            Guid organizationUnitId,
            Guid? terminalId,
            DateTime sequenceDate,
            Func<OrderSequence> factory,
            CancellationToken cancellationToken = default)
        {
            var date = sequenceDate.Date;
            var dbContext = await GetDbContextAsync();
            var set = dbContext.Set<OrderSequence>();

            // ÖNCE change tracker: aynı Unit of Work içinde bu sayaç zaten oluşturulmuş ama henüz
            // kaydedilmemiş olabilir. LINQ sorgusu onu GÖRMEZ; atlanırsa ikinci bir satır eklenir
            // ve unique index ihlal edilir.
            var tracked = set.Local.FirstOrDefault(x =>
                x.OrganizationUnitId == organizationUnitId &&
                x.TerminalId == terminalId &&
                x.SequenceDate == date);

            if (tracked != null)
            {
                return tracked;
            }

            var existing = await set.FirstOrDefaultAsync(
                x => x.OrganizationUnitId == organizationUnitId &&
                     x.TerminalId == terminalId &&
                     x.SequenceDate == date,
                cancellationToken);

            if (existing != null)
            {
                return existing;
            }

            var created = factory();
            await set.AddAsync(created, cancellationToken);
            return created;
        }
    }
}
