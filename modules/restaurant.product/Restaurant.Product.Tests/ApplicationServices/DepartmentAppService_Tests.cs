using System;
using System.Linq;
using System.Threading.Tasks;
using Restaurant.Products.Dtos;
using Restaurant.Products.Entities;
using Restaurant.Products.Services;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Products.Tests.ApplicationServices;

/// <summary>bkz. REST-218 - departman (gelir merkezi) CRUD'u. ProductCategoryAppService_Tests İLE AYNI desen, ama OU-scoped (her testte _currentOu.Change gerekir).</summary>
public class DepartmentAppService_Tests : ProductIntegrationTestBase
{
    private readonly IDepartmentAppService _departmentAppService;
    private readonly IProductVariantsAppService _productVariantsAppService;
    private readonly IProductsAppService _productsAppService;
    private readonly IRepository<ProductCategory, Guid> _categoryRepository;
    private readonly IRepository<Department, Guid> _departmentRepository;
    private readonly ICurrentOrganizationUnit _currentOu;
    private readonly IDataFilter _dataFilter;

    public DepartmentAppService_Tests()
    {
        _departmentAppService = GetRequiredService<IDepartmentAppService>();
        _productVariantsAppService = GetRequiredService<IProductVariantsAppService>();
        _productsAppService = GetRequiredService<IProductsAppService>();
        _categoryRepository = GetRequiredService<IRepository<ProductCategory, Guid>>();
        _departmentRepository = GetRequiredService<IRepository<Department, Guid>>();
        _currentOu = GetRequiredService<ICurrentOrganizationUnit>();
        _dataFilter = GetRequiredService<IDataFilter>();
    }

    [Fact]
    public async Task Should_Create_Department_When_Input_Is_Valid()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());

            var dto = await _departmentAppService.CreateAsync(new CreateDepartmentDto
            {
                Name = "Bar",
                DisplayOrder = 1
            });

            dto.ShouldNotBeNull();
            dto.Id.ShouldNotBe(Guid.Empty);
            dto.Name.ShouldBe("Bar");
            dto.IsActive.ShouldBeTrue();
            dto.DisplayOrder.ShouldBe(1);
        });
    }

    [Fact]
    public async Task Should_Throw_When_Creating_Department_Without_Current_OrganizationUnit()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _departmentAppService.CreateAsync(new CreateDepartmentDto { Name = "Orphan" });
            });

            exception.Code.ShouldBe("Shared:OrganizationUnit:CurrentNotSelected");
        });
    }

    [Fact]
    public async Task Should_Only_List_Departments_Of_Current_OrganizationUnit()
    {
        // bkz. ProductTestsModule - IMultiOrganizationUnit filtresi bu test modülünde varsayılan
        // KAPALI; OU izolasyonunu doğrulayan testler (Order/Inventory.Tests İLE AYNI desen) kendi
        // içinde açar.
        using (_dataFilter.Enable<IMultiOrganizationUnit>())
        {
            var ou1 = Guid.NewGuid();
            var ou2 = Guid.NewGuid();

            await WithUnitOfWorkAsync(async () =>
            {
                _currentOu.Change(ou1);
                await _departmentAppService.CreateAsync(new CreateDepartmentDto { Name = "OU1 Bar" });
            });

            await WithUnitOfWorkAsync(async () =>
            {
                _currentOu.Change(ou2);
                await _departmentAppService.CreateAsync(new CreateDepartmentDto { Name = "OU2 Kitchen" });
            });

            await WithUnitOfWorkAsync(async () =>
            {
                _currentOu.Change(ou1);
                var result = await _departmentAppService.GetListAsync(new GetDepartmentListInput());

                result.Items.ShouldContain(d => d.Name == "OU1 Bar");
                result.Items.ShouldNotContain(d => d.Name == "OU2 Kitchen");
            });
        }
    }

    [Fact]
    public async Task Should_Throw_EntityNotFoundException_When_Department_Does_Not_Exist()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());

            var exception = await Record.ExceptionAsync(async () =>
            {
                await _departmentAppService.GetAsync(Guid.NewGuid());
            });

            exception.ShouldNotBeNull();
            exception.ShouldBeAssignableTo<EntityNotFoundException>();
        });
    }

    [Fact]
    public async Task Should_Get_Lookup_With_Active_Departments_Only()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());

            var active = await _departmentAppService.CreateAsync(new CreateDepartmentDto { Name = "Active Dept" });
            var inactive = await _departmentAppService.CreateAsync(new CreateDepartmentDto { Name = "Inactive Dept" });
            await _departmentAppService.DeactivateAsync(inactive.Id);

            var lookup = await _departmentAppService.GetLookupAsync();

            lookup.ShouldContain(d => d.Id == active.Id);
            lookup.ShouldNotContain(d => d.Id == inactive.Id);
        });
    }

    [Fact]
    public async Task Should_Update_Department_Fields()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());

            var department = await _departmentAppService.CreateAsync(new CreateDepartmentDto { Name = "Original" });

            var updated = await _departmentAppService.UpdateAsync(department.Id, new UpdateDepartmentDto
            {
                Name = "Renamed",
                DisplayOrder = 9
            });

            updated.Name.ShouldBe("Renamed");
            updated.DisplayOrder.ShouldBe(9);
        });
    }

    [Fact]
    public async Task Should_Activate_And_Deactivate_Department()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());

            var department = await _departmentAppService.CreateAsync(new CreateDepartmentDto { Name = "Togglable" });

            var deactivated = await _departmentAppService.DeactivateAsync(department.Id);
            deactivated.IsActive.ShouldBeFalse();

            var reactivated = await _departmentAppService.ActivateAsync(department.Id);
            reactivated.IsActive.ShouldBeTrue();
        });
    }

    [Fact]
    public async Task Should_Delete_Department_Without_Assigned_Variants()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());

            var department = await _departmentAppService.CreateAsync(new CreateDepartmentDto { Name = "Deletable" });

            await _departmentAppService.DeleteAsync(department.Id);

            var exists = await _departmentRepository.AnyAsync(d => d.Id == department.Id);
            exists.ShouldBeFalse();
        });
    }

    /// <summary>bkz. REST-218 kabul kriteri - "Departman silinirken bağlı varyant varsa engelleniyor".</summary>
    [Fact]
    public async Task Should_Throw_When_Deleting_Department_With_Assigned_Variant()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());

            var department = await _departmentAppService.CreateAsync(new CreateDepartmentDto { Name = "In Use" });

            var category = await CreateTestCategoryAsync();
            var product = await _productsAppService.CreateAsync(new CreateProductDto
            {
                Name = "Kola",
                Code = $"DEPT-PRD-{Guid.NewGuid():N}".Substring(0, 20),
                CategoryId = category.Id,
                Price = 20m,
                Unit = "pcs",
                Currency = "TRY"
            });
            var variant = (await _productVariantsAppService.GetListAsync(product.Id)).Single();

            await _productVariantsAppService.UpdateAsync(variant.Id, new UpdateProductVariantDto
            {
                Name = variant.Name,
                Price = variant.Price,
                Unit = variant.Unit,
                DisplayOrder = variant.DisplayOrder,
                StockMode = variant.StockMode,
                DepartmentId = department.Id
            });

            var list = await _departmentAppService.GetListAsync(new GetDepartmentListInput());
            list.Items.Single(item => item.Id == department.Id).AssignedVariantCount.ShouldBe(1);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _departmentAppService.DeleteAsync(department.Id);
            });

            exception.Code.ShouldBe("Product:DepartmentHasAssignedVariants");
        });
    }

    private async Task<ProductCategory> CreateTestCategoryAsync(string name = "Test Category")
    {
        var code = $"DEPT-CAT-{Guid.NewGuid():N}".Substring(0, 15);
        var category = new ProductCategory(Guid.NewGuid(), name, code);
        return await _categoryRepository.InsertAsync(category, autoSave: true);
    }
}
