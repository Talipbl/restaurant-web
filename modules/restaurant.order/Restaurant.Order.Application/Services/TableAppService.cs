using Microsoft.AspNetCore.Authorization;
using Restaurant.Order.Dtos;
using Restaurant.Order.Services;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using System;
using System.Linq;
using System.Linq.Dynamic.Core;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;
using TableEntity = Restaurant.Order.Entities.Table;

namespace Restaurant.Order.Services
{
    public class TableAppService : AppService, ITableAppService
    {
        private readonly IRepository<TableEntity, Guid> _tableRepository;
        private readonly ICurrentOrganizationUnit _currentOu;

        public TableAppService(
            IRepository<TableEntity, Guid> tableRepository,
            ICurrentOrganizationUnit currentOu)
        {
            _tableRepository = tableRepository;
            _currentOu = currentOu;
        }

        [Authorize(Policy = OrderPermissions.Tables.View)]
        public virtual async Task<TableDto> GetAsync(Guid id)
        {
            var table = await _tableRepository.GetAsync(id);
            return ObjectMapper.Map<TableEntity, TableDto>(table);
        }

        [Authorize(Policy = OrderPermissions.Tables.View)]
        public virtual async Task<PagedResultDto<TableDto>> GetListAsync(GetTableListDto input)
        {
            var queryable = await _tableRepository.GetQueryableAsync();

            if (input.IsOccupied.HasValue)
            {
                queryable = queryable.Where(x => x.IsOccupied == input.IsOccupied.Value);
            }

            if (!string.IsNullOrWhiteSpace(input.Filter))
            {
                queryable = queryable.Where(x => x.Number.Contains(input.Filter));
            }

            var totalCount = queryable.Count();

            var sorting = string.IsNullOrWhiteSpace(input.Sorting) ? nameof(TableEntity.Number) : input.Sorting;

            var tables = queryable
                .OrderBy(sorting)
                .Skip(input.SkipCount)
                .Take(input.MaxResultCount)
                .ToList();

            var dtos = tables.Select(x => ObjectMapper.Map<TableEntity, TableDto>(x)).ToList();

            return new PagedResultDto<TableDto>(totalCount, dtos);
        }

        [Authorize(Policy = OrderPermissions.Tables.Create)]
        public virtual async Task<TableDto> CreateAsync(CreateTableDto input)
        {
            var organizationUnitId = OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);

            await EnsureNumberNotDuplicateAsync(organizationUnitId, input.Number, excludeId: null);

            var table = new TableEntity(GuidGenerator.Create(), organizationUnitId, input.Number);
            await _tableRepository.InsertAsync(table, autoSave: true);

            return ObjectMapper.Map<TableEntity, TableDto>(table);
        }

        [Authorize(Policy = OrderPermissions.Tables.Update)]
        public virtual async Task<TableDto> UpdateAsync(Guid id, UpdateTableDto input)
        {
            var table = await _tableRepository.GetAsync(id);

            await EnsureNumberNotDuplicateAsync(table.OrganizationUnitId, input.Number, excludeId: id);

            table.SetNumber(input.Number);
            await _tableRepository.UpdateAsync(table, autoSave: true);

            return ObjectMapper.Map<TableEntity, TableDto>(table);
        }

        [Authorize(Policy = OrderPermissions.Tables.Delete)]
        public virtual async Task DeleteAsync(Guid id)
        {
            var table = await _tableRepository.GetAsync(id);

            if (table.IsOccupied)
            {
                throw new BusinessException(OrderErrorCodes.OccupiedTableCannotBeDeleted)
                    .WithData("TableNumber", table.Number);
            }

            await _tableRepository.DeleteAsync(table, autoSave: true);
        }

        private async Task EnsureNumberNotDuplicateAsync(Guid organizationUnitId, string number, Guid? excludeId)
        {
            var isDuplicate = await _tableRepository.AnyAsync(x =>
                x.OrganizationUnitId == organizationUnitId &&
                x.Number == number &&
                x.Id != excludeId);

            if (isDuplicate)
            {
                throw new BusinessException(OrderErrorCodes.DuplicateTableNumber)
                    .WithData("Number", number);
            }
        }
    }
}
