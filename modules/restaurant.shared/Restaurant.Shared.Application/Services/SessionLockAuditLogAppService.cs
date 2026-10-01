using Microsoft.AspNetCore.Authorization;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Permissions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;

namespace Restaurant.Shared.Security
{
    public class SessionLockAuditLogAppService : AppService, ISessionLockAuditLogAppService
    {
        private readonly IRepository<SessionLockAuditLog, Guid> _repository;
        private readonly IRepository<IdentityUser, Guid> _userRepository;
        private readonly IOrganizationUnitRepository _organizationUnitRepository;

        public SessionLockAuditLogAppService(
            IRepository<SessionLockAuditLog, Guid> repository,
            IRepository<IdentityUser, Guid> userRepository,
            IOrganizationUnitRepository organizationUnitRepository)
        {
            _repository = repository;
            _userRepository = userRepository;
            _organizationUnitRepository = organizationUnitRepository;
        }

        [Authorize(Policy = SharedPermissions.SessionLock.ViewAuditLog)]
        public async Task<PagedResultDto<SessionLockAuditLogDto>> GetListAsync(GetSessionLockAuditLogListInput input)
        {
            var queryable = await _repository.GetQueryableAsync();

            if (input.OrganizationUnitId.HasValue)
            {
                queryable = queryable.Where(x => x.OrganizationUnitId == input.OrganizationUnitId.Value);
            }

            if (input.UserId.HasValue)
            {
                queryable = queryable.Where(x => x.UserId == input.UserId.Value);
            }

            if (input.EventType.HasValue)
            {
                var eventType = (SessionLockEventType)input.EventType.Value;
                queryable = queryable.Where(x => x.EventType == eventType);
            }

            if (input.FromDate.HasValue)
            {
                queryable = queryable.Where(x => x.CreationTime >= input.FromDate.Value);
            }

            if (input.ToDate.HasValue)
            {
                queryable = queryable.Where(x => x.CreationTime <= input.ToDate.Value);
            }

            var totalCount = queryable.Count();

            var logs = queryable
                .OrderByDescending(x => x.CreationTime)
                .Skip(input.SkipCount)
                .Take(input.MaxResultCount)
                .ToList();

            var dtos = await MapToDtosAsync(logs);
            return new PagedResultDto<SessionLockAuditLogDto>(totalCount, dtos);
        }

        private async Task<List<SessionLockAuditLogDto>> MapToDtosAsync(List<SessionLockAuditLog> logs)
        {
            if (logs.Count == 0)
            {
                return new List<SessionLockAuditLogDto>();
            }

            var userIds = logs.Select(x => x.UserId).Distinct().ToList();
            var users = await _userRepository.GetListAsync(u => userIds.Contains(u.Id));
            // Adı girilmemiş kullanıcıda "Ad Soyad" tek bir boşluğa düşer; o durumda kullanıcı adını göster
            // (BusinessDayAppService ve CashSessionAppService ile aynı kural).
            var userNameById = users.ToDictionary(u => u.Id, u => u.Name is { Length: > 0 } ? $"{u.Name} {u.Surname}".Trim() : u.UserName);

            var ouIds = logs.Where(x => x.OrganizationUnitId.HasValue).Select(x => x.OrganizationUnitId!.Value).Distinct().ToList();
            var organizationUnits = ouIds.Count > 0
                ? (await _organizationUnitRepository.GetListAsync()).Where(ou => ouIds.Contains(ou.Id)).ToDictionary(ou => ou.Id)
                : new Dictionary<Guid, OrganizationUnit>();

            return logs.Select(log => new SessionLockAuditLogDto
            {
                Id = log.Id,
                UserId = log.UserId,
                UserName = userNameById.GetValueOrDefault(log.UserId),
                OrganizationUnitId = log.OrganizationUnitId,
                OrganizationUnitDisplayName = log.OrganizationUnitId.HasValue
                    ? organizationUnits.GetValueOrDefault(log.OrganizationUnitId.Value)?.DisplayName
                    : null,
                EventType = (int)log.EventType,
                IpAddress = log.IpAddress,
                OccurredAt = log.CreationTime
            }).ToList();
        }
    }
}
