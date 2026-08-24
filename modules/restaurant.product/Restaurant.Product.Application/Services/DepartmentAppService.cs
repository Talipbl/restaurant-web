using Microsoft.AspNetCore.Authorization;
using Restaurant.Products.Dtos;
using Restaurant.Products.Entities;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using static Restaurant.Products.Permissions.ProductPermissions;

namespace Restaurant.Products.Services
{
    /// <summary>bkz. REST-218 - gelir merkezi CRUD'u; ProductCategoryAppService İLE AYNI desen, ama OU-scoped.</summary>
    public class DepartmentAppService : AppService, IDepartmentAppService
    {
        private readonly IRepository<Department, Guid> _departmentRepository;
        private readonly IRepository<ProductVariant, Guid> _productVariantRepository;
        private readonly ICurrentOrganizationUnit _currentOu;
        private readonly IDataFilter _dataFilter;

        public DepartmentAppService(
            IRepository<Department, Guid> departmentRepository,
            IRepository<ProductVariant, Guid> productVariantRepository,
            ICurrentOrganizationUnit currentOu,
            IDataFilter dataFilter)
        {
            _departmentRepository = departmentRepository;
            _productVariantRepository = productVariantRepository;
            _currentOu = currentOu;
            _dataFilter = dataFilter;
        }

        public async Task<DepartmentDto> GetAsync(Guid id)
        {
            var department = await _departmentRepository.GetAsync(id);
            return await MapWithAssignedVariantCountAsync(department);
        }

        public async Task<PagedResultDto<DepartmentDto>> GetListAsync(GetDepartmentListInput input)
        {
            var queryable = await _departmentRepository.GetQueryableAsync();

            if (input.IsActive.HasValue)
            {
                queryable = queryable.Where(d => d.IsActive == input.IsActive.Value);
            }

            if (!string.IsNullOrWhiteSpace(input.Filter))
            {
                queryable = queryable.Where(d => d.Name.Contains(input.Filter));
            }

            var totalCount = queryable.Count();

            var departments = queryable
                .OrderBy(d => d.DisplayOrder)
                .ThenBy(d => d.Name)
                .Skip(input.SkipCount)
                .Take(input.MaxResultCount)
                .ToList();

            var departmentIds = departments.Select(d => d.Id).ToList();
            var variantCounts = new Dictionary<Guid, int>();
            if (departmentIds.Count > 0)
            {
                var variants = await _productVariantRepository.GetQueryableAsync();
                variantCounts = variants
                    .Where(v => v.DepartmentId.HasValue && departmentIds.Contains(v.DepartmentId.Value))
                    .GroupBy(v => v.DepartmentId!.Value)
                    .ToDictionary(group => group.Key, group => group.Count());
            }

            var dtos = ObjectMapper.Map<List<Department>, List<DepartmentDto>>(departments);
            foreach (var dto in dtos)
            {
                dto.AssignedVariantCount = variantCounts.GetValueOrDefault(dto.Id);
            }
            return new PagedResultDto<DepartmentDto>(totalCount, dtos);
        }

        public async Task<List<DepartmentLookupDto>> GetLookupAsync()
        {
            var departments = await _departmentRepository.GetListAsync(d => d.IsActive);
            return ObjectMapper.Map<List<Department>, List<DepartmentLookupDto>>(
                departments.OrderBy(d => d.DisplayOrder).ThenBy(d => d.Name).ToList());
        }

        [Authorize(Policy = Departments.Create)]
        public async Task<DepartmentDto> CreateAsync(CreateDepartmentDto input)
        {
            var organizationUnitId = OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);

            var department = new Department(GuidGenerator.Create(), organizationUnitId, input.Name);
            department.SetDisplayOrder(input.DisplayOrder);

            await _departmentRepository.InsertAsync(department);

            return await MapWithAssignedVariantCountAsync(department);
        }

        [Authorize(Policy = Departments.Update)]
        public async Task<DepartmentDto> UpdateAsync(Guid id, UpdateDepartmentDto input)
        {
            var department = await _departmentRepository.GetAsync(id);

            department.SetName(input.Name);
            department.SetDisplayOrder(input.DisplayOrder);

            await _departmentRepository.UpdateAsync(department);

            return await MapWithAssignedVariantCountAsync(department);
        }

        /// <summary>bkz. REST-218 kabul kriteri - bağlı varyant varsa reddedilir (ProductCategory.DeleteAsync İLE AYNI koruma stili).</summary>
        [Authorize(Policy = Departments.Delete)]
        public async Task DeleteAsync(Guid id)
        {
            var hasAssignedVariants = await _productVariantRepository.AnyAsync(v => v.DepartmentId == id);
            if (hasAssignedVariants)
            {
                throw new BusinessException(ProductErrorCodes.DepartmentHasAssignedVariants)
                    .WithData("DepartmentId", id);
            }

            await _departmentRepository.DeleteAsync(id);
        }

        [Authorize(Policy = Departments.Update)]
        public async Task<DepartmentDto> ActivateAsync(Guid id)
        {
            var department = await _departmentRepository.GetAsync(id);
            department.Activate();
            await _departmentRepository.UpdateAsync(department);

            return await MapWithAssignedVariantCountAsync(department);
        }

        [Authorize(Policy = Departments.Update)]
        public async Task<DepartmentDto> DeactivateAsync(Guid id)
        {
            var department = await _departmentRepository.GetAsync(id);
            department.Deactivate();
            await _departmentRepository.UpdateAsync(department);

            return await MapWithAssignedVariantCountAsync(department);
        }

        /// <summary>
        /// bkz. REST-219 - çağıran taraf (DayEndReportGenerator) belirli bir şubenin (Order'dan
        /// gelen VariantSales) varyantlarını çözer; ambient current-OU'dan BAĞIMSIZ olmalı (rapor
        /// üretimi herhangi bir kullanıcı isteği/current-OU bağlamında tetiklenebilir) - bu yüzden
        /// Department'ın IMultiOrganizationUnit filtresi GetOpenOrderCountAsync İLE AYNI gerekçeyle
        /// devre dışı bırakılır.
        /// </summary>
        public async Task<List<VariantDepartmentDto>> GetVariantDepartmentsAsync(List<Guid> productVariantIds)
        {
            var variants = await _productVariantRepository.GetListAsync(v => productVariantIds.Contains(v.Id));

            var departmentIds = variants.Where(v => v.DepartmentId.HasValue).Select(v => v.DepartmentId!.Value).Distinct().ToList();

            Dictionary<Guid, string> departmentNames;
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var departments = await _departmentRepository.GetListAsync(d => departmentIds.Contains(d.Id));
                departmentNames = departments.ToDictionary(d => d.Id, d => d.Name);
            }

            return variants.Select(v => new VariantDepartmentDto
            {
                ProductVariantId = v.Id,
                DepartmentId = v.DepartmentId,
                DepartmentName = v.DepartmentId.HasValue ? departmentNames.GetValueOrDefault(v.DepartmentId.Value) : null
            }).ToList();
        }

        private async Task<DepartmentDto> MapWithAssignedVariantCountAsync(Department department)
        {
            var dto = ObjectMapper.Map<Department, DepartmentDto>(department);
            dto.AssignedVariantCount = await _productVariantRepository.CountAsync(v => v.DepartmentId == department.Id);
            return dto;
        }
    }
}
