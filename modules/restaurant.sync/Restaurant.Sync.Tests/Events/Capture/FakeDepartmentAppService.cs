using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Restaurant.Products.Dtos;
using Restaurant.Products.Services;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Sync.Tests.Events.Capture;

/// <summary>
/// Gün sonu raporu bölüm adlarını bu servisten okur; ürün uygulama modülü bu test host'unda yüklü
/// değildir. Kutuda iş günü kapatma testi yalnız komut ve olay yazımına bakar, bölüm boş döner.
/// </summary>
public sealed class FakeDepartmentAppService : IDepartmentAppService
{
    public Task<List<VariantDepartmentDto>> GetVariantDepartmentsAsync(List<Guid> productVariantIds) =>
        Task.FromResult(new List<VariantDepartmentDto>());

    public Task<DepartmentDto> GetAsync(Guid id) => throw new NotSupportedException();

    public Task<PagedResultDto<DepartmentDto>> GetListAsync(GetDepartmentListInput input) => throw new NotSupportedException();

    public Task<List<DepartmentLookupDto>> GetLookupAsync() => throw new NotSupportedException();

    public Task<DepartmentDto> CreateAsync(CreateDepartmentDto input) => throw new NotSupportedException();

    public Task<DepartmentDto> UpdateAsync(Guid id, UpdateDepartmentDto input) => throw new NotSupportedException();

    public Task DeleteAsync(Guid id) => throw new NotSupportedException();

    public Task<DepartmentDto> ActivateAsync(Guid id) => throw new NotSupportedException();

    public Task<DepartmentDto> DeactivateAsync(Guid id) => throw new NotSupportedException();
}
