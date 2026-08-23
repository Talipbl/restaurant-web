using Restaurant.Products.Dtos;
using Restaurant.Products.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Shared.Tests.Fakes
{
    /// <summary>
    /// bkz. REST-219 - FakeOrderAppService İLE AYNI desen/gerekçe: SharedTestsModule, gerçek Product
    /// modülünü yüklemiyor - yalnızca ProductApplicationContractsModule (arayüzler) yüklü, gerçek
    /// DepartmentAppService DEĞİL. Yalnızca DayEndReportGenerator'ın FİİLEN çağırdığı üye
    /// (GetVariantDepartmentsAsync) anlamlıdır; diğerleri bu pakette hiç tetiklenmez.
    /// </summary>
    public class FakeDepartmentAppService : IDepartmentAppService
    {
        private readonly Dictionary<Guid, VariantDepartmentDto> _departmentsByVariant = new();

        public void SetVariantDepartment(Guid productVariantId, Guid? departmentId, string? departmentName)
        {
            _departmentsByVariant[productVariantId] = new VariantDepartmentDto
            {
                ProductVariantId = productVariantId,
                DepartmentId = departmentId,
                DepartmentName = departmentName
            };
        }

        public Task<List<VariantDepartmentDto>> GetVariantDepartmentsAsync(List<Guid> productVariantIds)
        {
            var result = productVariantIds
                .Where(id => _departmentsByVariant.ContainsKey(id))
                .Select(id => _departmentsByVariant[id])
                .ToList();

            return Task.FromResult(result);
        }

        public Task<DepartmentDto> GetAsync(Guid id) => throw new NotImplementedException();

        public Task<PagedResultDto<DepartmentDto>> GetListAsync(GetDepartmentListInput input) => throw new NotImplementedException();

        public Task<List<DepartmentLookupDto>> GetLookupAsync() => throw new NotImplementedException();

        public Task<DepartmentDto> CreateAsync(CreateDepartmentDto input) => throw new NotImplementedException();

        public Task<DepartmentDto> UpdateAsync(Guid id, UpdateDepartmentDto input) => throw new NotImplementedException();

        public Task DeleteAsync(Guid id) => throw new NotImplementedException();

        public Task<DepartmentDto> ActivateAsync(Guid id) => throw new NotImplementedException();

        public Task<DepartmentDto> DeactivateAsync(Guid id) => throw new NotImplementedException();
    }
}
