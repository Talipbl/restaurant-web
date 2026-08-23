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

        public DepartmentAppService(
            IRepository<Department, Guid> departmentRepository,
            IRepository<ProductVariant, Guid> productVariantRepository,
            ICurrentOrganizationUnit currentOu)
        {
            _departmentRepository = departmentRepository;
            _productVariantRepository = productVariantRepository;
            _currentOu = currentOu;
        }

        public async Task<DepartmentDto> GetAsync(Guid id)
        {
            var department = await _departmentRepository.GetAsync(id);
            return ObjectMapper.Map<Department, DepartmentDto>(department);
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

            var dtos = ObjectMapper.Map<List<Department>, List<DepartmentDto>>(departments);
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

            return ObjectMapper.Map<Department, DepartmentDto>(department);
        }

        [Authorize(Policy = Departments.Update)]
        public async Task<DepartmentDto> UpdateAsync(Guid id, UpdateDepartmentDto input)
        {
            var department = await _departmentRepository.GetAsync(id);

            department.SetName(input.Name);
            department.SetDisplayOrder(input.DisplayOrder);

            await _departmentRepository.UpdateAsync(department);

            return ObjectMapper.Map<Department, DepartmentDto>(department);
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

            return ObjectMapper.Map<Department, DepartmentDto>(department);
        }

        [Authorize(Policy = Departments.Update)]
        public async Task<DepartmentDto> DeactivateAsync(Guid id)
        {
            var department = await _departmentRepository.GetAsync(id);
            department.Deactivate();
            await _departmentRepository.UpdateAsync(department);

            return ObjectMapper.Map<Department, DepartmentDto>(department);
        }
    }
}
