using Microsoft.EntityFrameworkCore;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Repositories;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace Restaurant.Shared.EntityFrameworkCore.Repositories
{
    public class EfCoreDeviceCommandRepository
        : EfCoreRepository<SharedDbContext, DeviceCommand, Guid>, IDeviceCommandRepository
    {
        public EfCoreDeviceCommandRepository(IDbContextProvider<SharedDbContext> dbContextProvider)
            : base(dbContextProvider)
        {
        }

        public async Task<DeviceCommand?> FindByIdempotencyKeyAsync(
            string idempotencyKey, CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();

            return await query
                .FirstOrDefaultAsync(c => c.IdempotencyKey == idempotencyKey, GetCancellationToken(cancellationToken));
        }

        public async Task<List<DeviceCommand>> GetClaimableAsync(
            Guid organizationUnitId,
            DateTime now,
            int maxResultCount = 1,
            CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();

            return await query
                .Where(c => c.OrganizationUnitId == organizationUnitId)
                .Where(c =>
                    // Zamanı gelmiş bekleyen/başarısız işler
                    ((c.Status == DeviceCommandStatus.Pending || c.Status == DeviceCommandStatus.Failed)
                        && (c.NextAttemptAt == null || c.NextAttemptAt <= now))
                    // Kirası düşmüş, sahipsiz kalmış işler
                    || (c.Status == DeviceCommandStatus.Claimed
                        && c.LeaseExpiresAt != null && c.LeaseExpiresAt <= now))
                .OrderBy(c => c.CreationTime)
                .Take(maxResultCount)
                .ToListAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<List<DeviceCommand>> GetNeedingAttentionAsync(
            Guid organizationUnitId, CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();

            return await query
                .Where(c => c.OrganizationUnitId == organizationUnitId)
                .Where(c => c.Status == DeviceCommandStatus.DeadLettered || c.Status == DeviceCommandStatus.Unknown)
                .OrderByDescending(c => c.CreationTime)
                .ToListAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<int> CountPendingAsync(
            Guid organizationUnitId, DateTime now, CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();

            return await query
                .Where(c => c.OrganizationUnitId == organizationUnitId)
                .Where(c => c.Status == DeviceCommandStatus.Pending
                    || c.Status == DeviceCommandStatus.Failed
                    || c.Status == DeviceCommandStatus.Claimed)
                .CountAsync(GetCancellationToken(cancellationToken));
        }
    }
}
