using Microsoft.AspNetCore.Mvc;
using Restaurant.Inventory.DTOs.SupplierDtos;
using Restaurant.Inventory.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Restaurant.Inventory.Web.Pages.Suppliers;

public class IndexModel : InventoryPageModel
{
    public List<SupplierDto> Suppliers { get; set; } = new();

    [BindProperty(SupportsGet = true)]
    public string Filter { get; set; }

    [BindProperty(SupportsGet = true)]
    public bool? FilterIsActive { get; set; }

    [BindProperty]
    public CreateSupplierDto NewSupplier { get; set; } = new();

    [BindProperty]
    public Guid EditingSupplierId { get; set; }

    [BindProperty]
    public UpdateSupplierDto EditingSupplier { get; set; } = new();

    private readonly ISupplierAppService _supplierAppService;

    public IndexModel(ISupplierAppService supplierAppService)
    {
        _supplierAppService = supplierAppService;
    }

    public async Task OnGetAsync()
    {
        await LoadSuppliersAsync();
    }

    public async Task<IActionResult> OnPostCreateAsync()
    {
        ModelState.Clear();
        if (!TryValidateModel(NewSupplier, nameof(NewSupplier)))
        {
            await LoadSuppliersAsync();
            return Page();
        }

        await _supplierAppService.CreateAsync(NewSupplier);
        return RedirectToPage(new { Filter, FilterIsActive });
    }

    public async Task<IActionResult> OnPostUpdateAsync()
    {
        ModelState.Clear();
        if (!TryValidateModel(EditingSupplier, nameof(EditingSupplier)))
        {
            await LoadSuppliersAsync();
            return Page();
        }

        await _supplierAppService.UpdateAsync(EditingSupplierId, EditingSupplier);
        return RedirectToPage(new { Filter, FilterIsActive });
    }

    public async Task<IActionResult> OnPostDeleteAsync(Guid id)
    {
        await _supplierAppService.DeleteAsync(id);
        return RedirectToPage(new { Filter, FilterIsActive });
    }

    public async Task<IActionResult> OnPostActivateAsync(Guid id)
    {
        await _supplierAppService.ActivateAsync(id);
        return RedirectToPage(new { Filter, FilterIsActive });
    }

    public async Task<IActionResult> OnPostDeactivateAsync(Guid id)
    {
        await _supplierAppService.DeactivateAsync(id);
        return RedirectToPage(new { Filter, FilterIsActive });
    }

    private async Task LoadSuppliersAsync()
    {
        var result = await _supplierAppService.GetListAsync(new GetSupplierListDto
        {
            MaxResultCount = 1000,
            Filter = Filter,
            IsActive = FilterIsActive
        });

        Suppliers = result.Items.ToList();
    }
}
