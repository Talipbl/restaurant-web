using System;
using System.Threading.Tasks;
using Restaurant.Inventory.DTOs.SupplierDtos;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Services;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Inventory.Tests.ApplicationServices;

public class SupplierAppService_Tests : InventoryIntegrationTestBase
{
    private readonly ISupplierAppService _supplierAppService;
    private readonly IRepository<Supplier, Guid> _supplierRepository;

    private static int _identitySequence;

    public SupplierAppService_Tests()
    {
        _supplierAppService = GetRequiredService<ISupplierAppService>();
        _supplierRepository = GetRequiredService<IRepository<Supplier, Guid>>();
    }

    #region Create

    [Fact]
    public async Task Should_Create_Supplier_When_Input_Is_Valid()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var dto = await _supplierAppService.CreateAsync(NewSupplier("Acme Foods", "SUP-ACME"));

            dto.ShouldNotBeNull();
            dto.Id.ShouldNotBe(Guid.Empty);
            dto.Title.ShouldBe("Acme Foods");
            dto.Code.ShouldBe("SUP-ACME");
            dto.IsActive.ShouldBeTrue();
        });
    }

    [Fact]
    public async Task Should_Throw_When_Creating_Supplier_With_Duplicate_Code()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            await _supplierAppService.CreateAsync(NewSupplier("First", "DUP-SUP"));

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _supplierAppService.CreateAsync(NewSupplier("Second", "DUP-SUP"));
            });

            exception.Code.ShouldBe("Inventory:DuplicateSupplierCode");
        });
    }

    [Fact]
    public async Task Should_Throw_When_Creating_Supplier_With_Duplicate_IdentityNumber()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var sharedIdentityNumber = NextIdentityNumber();

            await _supplierAppService.CreateAsync(new CreateSupplierDto
            {
                Title = "First",
                Code = "IDN-001",
                IdentityNumber = sharedIdentityNumber
            });

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _supplierAppService.CreateAsync(new CreateSupplierDto
                {
                    Title = "Second",
                    Code = "IDN-002",
                    IdentityNumber = sharedIdentityNumber
                });
            });

            exception.Code.ShouldBe("Inventory:DuplicateSupplierVknTckn");
        });
    }

    #endregion

    #region Get / GetList / Lookup

    [Fact]
    public async Task Should_Get_Supplier_By_Id()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var created = await _supplierAppService.CreateAsync(NewSupplier("Gettable", "SUP-GET"));

            var fetched = await _supplierAppService.GetAsync(created.Id);

            fetched.Id.ShouldBe(created.Id);
            fetched.Title.ShouldBe("Gettable");
        });
    }

    [Fact]
    public async Task Should_Throw_EntityNotFoundException_When_Supplier_Does_Not_Exist()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Record.ExceptionAsync(async () =>
            {
                await _supplierAppService.GetAsync(Guid.NewGuid());
            });

            exception.ShouldNotBeNull();
            exception.ShouldBeAssignableTo<EntityNotFoundException>();
        });
    }

    [Fact]
    public async Task Should_Filter_List_By_IsActive()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var active = await _supplierAppService.CreateAsync(NewSupplier("Active Sup", "SUP-ACT"));
            var inactive = await _supplierAppService.CreateAsync(NewSupplier("Inactive Sup", "SUP-INACT"));
            await _supplierAppService.DeactivateAsync(inactive.Id);

            var result = await _supplierAppService.GetListAsync(new GetSupplierListDto { IsActive = true });

            result.Items.ShouldContain(s => s.Id == active.Id);
            result.Items.ShouldNotContain(s => s.Id == inactive.Id);
        });
    }

    [Fact]
    public async Task Should_Get_Lookup_With_Active_Suppliers_Only()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var active = await _supplierAppService.CreateAsync(NewSupplier("Lookup Active", "SUP-LKPA"));
            var inactive = await _supplierAppService.CreateAsync(NewSupplier("Lookup Inactive", "SUP-LKPI"));
            await _supplierAppService.DeactivateAsync(inactive.Id);

            var lookup = await _supplierAppService.GetLookupAsync();

            lookup.ShouldContain(s => s.Id == active.Id);
            lookup.ShouldNotContain(s => s.Id == inactive.Id);
        });
    }

    #endregion

    #region Update

    [Fact]
    public async Task Should_Update_Supplier_Fields()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var created = await _supplierAppService.CreateAsync(NewSupplier("Original", "SUP-UPD"));

            var updated = await _supplierAppService.UpdateAsync(created.Id, new UpdateSupplierDto
            {
                Title = "Renamed Supplier",
                Code = created.Code,
                IdentityNumber = created.IdentityNumber,
                IsActive = true
            });

            updated.Title.ShouldBe("Renamed Supplier");
        });
    }

    #endregion

    #region Delete / Activate / Deactivate

    [Fact]
    public async Task Should_Delete_Supplier()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var created = await _supplierAppService.CreateAsync(NewSupplier("To Delete", "SUP-DEL"));

            await _supplierAppService.DeleteAsync(created.Id);

            var exists = await _supplierRepository.AnyAsync(s => s.Id == created.Id);
            exists.ShouldBeFalse();
        });
    }

    [Fact]
    public async Task Should_Activate_And_Deactivate_Supplier()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var created = await _supplierAppService.CreateAsync(NewSupplier("Togglable", "SUP-TOG"));

            var deactivated = await _supplierAppService.DeactivateAsync(created.Id);
            deactivated.IsActive.ShouldBeFalse();

            var reactivated = await _supplierAppService.ActivateAsync(created.Id);
            reactivated.IsActive.ShouldBeTrue();
        });
    }

    #endregion

    #region Helpers

    private CreateSupplierDto NewSupplier(string title, string code)
    {
        return new CreateSupplierDto
        {
            Title = title,
            Code = code,
            IdentityNumber = NextIdentityNumber()
        };
    }

    private static string NextIdentityNumber()
    {
        var sequence = System.Threading.Interlocked.Increment(ref _identitySequence);
        return (10000000000L + sequence).ToString();
    }

    #endregion
}
