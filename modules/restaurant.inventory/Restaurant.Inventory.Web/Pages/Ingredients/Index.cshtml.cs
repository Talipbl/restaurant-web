using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Restaurant.Inventory.DTOs;
using Restaurant.Inventory.Services;
using Restaurant.Shared.Samples;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Restaurant.Inventory.Web.Pages.Ingredients;

public class IndexModel : InventoryPageModel
{
    public List<IngredientRow> Ingredients { get; set; } = new();

    public List<SelectListItem> SupplierItems { get; set; } = new();

    public List<SelectListItem> OrganizationUnitItems { get; set; } = new();

    public List<SelectListItem> BaseUnitItems { get; } = new()
    {
        new SelectListItem("Kilogram (kg)", "kg"),
        new SelectListItem("Gram (g)", "g"),
        new SelectListItem("Litre (lt)", "lt"),
        new SelectListItem("Mililitre (ml)", "ml"),
        new SelectListItem("Adet (pcs)", "pcs")
    };

    public List<SelectListItem> CurrencyItems { get; } = new()
    {
        new SelectListItem("TRY", "TRY"),
        new SelectListItem("USD", "USD"),
        new SelectListItem("EUR", "EUR")
    };

    [BindProperty(SupportsGet = true)]
    public string Filter { get; set; }

    [BindProperty(SupportsGet = true)]
    public bool? FilterIsActive { get; set; }

    [BindProperty(SupportsGet = true)]
    public bool? FilterIsBelowReorderPoint { get; set; }

    [BindProperty]
    public CreateIngredientDto NewIngredient { get; set; } = new();

    [BindProperty]
    public Guid EditingIngredientId { get; set; }

    [BindProperty]
    public UpdateIngredientDto EditingIngredient { get; set; } = new();

    [BindProperty]
    public Guid ConversionIngredientId { get; set; }

    [BindProperty]
    public CreateIngredientUnitConversionDto NewConversion { get; set; } = new();

    private readonly IIngredientAppService _ingredientAppService;
    private readonly ISupplierAppService _supplierAppService;
    private readonly IOrganizationUnitContextAppService _organizationUnitContextAppService;

    public IndexModel(
        IIngredientAppService ingredientAppService,
        ISupplierAppService supplierAppService,
        IOrganizationUnitContextAppService organizationUnitContextAppService)
    {
        _ingredientAppService = ingredientAppService;
        _supplierAppService = supplierAppService;
        _organizationUnitContextAppService = organizationUnitContextAppService;
    }

    public async Task OnGetAsync()
    {
        await LoadSupplierItemsAsync();
        await LoadOrganizationUnitItemsAsync();
        await LoadIngredientsAsync();
    }

    public async Task<IActionResult> OnPostCreateAsync()
    {
        ModelState.Clear();
        if (!TryValidateModel(NewIngredient, nameof(NewIngredient)))
        {
            await LoadSupplierItemsAsync();
            await LoadOrganizationUnitItemsAsync();
            await LoadIngredientsAsync();
            return Page();
        }

        await _ingredientAppService.CreateAsync(NewIngredient);
        return RedirectToPage(new { Filter, FilterIsActive, FilterIsBelowReorderPoint });
    }

    public async Task<IActionResult> OnPostUpdateAsync()
    {
        ModelState.Clear();
        if (!TryValidateModel(EditingIngredient, nameof(EditingIngredient)))
        {
            await LoadSupplierItemsAsync();
            await LoadOrganizationUnitItemsAsync();
            await LoadIngredientsAsync();
            return Page();
        }

        await _ingredientAppService.UpdateAsync(EditingIngredientId, EditingIngredient);
        return RedirectToPage(new { Filter, FilterIsActive, FilterIsBelowReorderPoint });
    }

    public async Task<IActionResult> OnPostDeleteAsync(Guid id)
    {
        await _ingredientAppService.DeleteAsync(id);
        return RedirectToPage(new { Filter, FilterIsActive, FilterIsBelowReorderPoint });
    }

    public async Task<IActionResult> OnPostActivateAsync(Guid id)
    {
        await _ingredientAppService.ActivateAsync(id);
        return RedirectToPage(new { Filter, FilterIsActive, FilterIsBelowReorderPoint });
    }

    public async Task<IActionResult> OnPostDeactivateAsync(Guid id)
    {
        await _ingredientAppService.DeactivateAsync(id);
        return RedirectToPage(new { Filter, FilterIsActive, FilterIsBelowReorderPoint });
    }

    public async Task<IActionResult> OnPostAddConversionAsync()
    {
        ModelState.Clear();
        if (!TryValidateModel(NewConversion, nameof(NewConversion)))
        {
            await LoadSupplierItemsAsync();
            await LoadOrganizationUnitItemsAsync();
            await LoadIngredientsAsync();
            return Page();
        }

        await _ingredientAppService.AddUnitConversionAsync(ConversionIngredientId, NewConversion);
        return RedirectToPage(new { Filter, FilterIsActive, FilterIsBelowReorderPoint });
    }

    public async Task<IActionResult> OnPostRemoveConversionAsync(Guid id, string unitCode)
    {
        await _ingredientAppService.RemoveUnitConversionAsync(id, unitCode);
        return RedirectToPage(new { Filter, FilterIsActive, FilterIsBelowReorderPoint });
    }

    private async Task LoadIngredientsAsync()
    {
        var result = await _ingredientAppService.GetListAsync(new GetIngredientListDto
        {
            MaxResultCount = 1000,
            Filter = Filter,
            IsActive = FilterIsActive,
            IsBelowReorderPoint = FilterIsBelowReorderPoint
        });

        var supplierNames = SupplierItems.ToDictionary(s => s.Value, s => s.Text);

        Ingredients = result.Items
            .Select(i => new IngredientRow
            {
                Ingredient = i,
                SupplierName = i.PreferredSupplierId.HasValue &&
                               supplierNames.TryGetValue(i.PreferredSupplierId.Value.ToString(), out var name)
                    ? name
                    : null
            })
            .ToList();
    }

    private async Task LoadSupplierItemsAsync()
    {
        var suppliers = await _supplierAppService.GetLookupAsync();

        SupplierItems = suppliers
            .Select(s => new SelectListItem { Value = s.Id.ToString(), Text = s.Title })
            .ToList();
    }

    private async Task LoadOrganizationUnitItemsAsync()
    {
        var context = await _organizationUnitContextAppService.GetAsync();

        OrganizationUnitItems = context.AccessibleOrganizationUnits
            .Select(ou => new SelectListItem { Value = ou.Id.ToString(), Text = ou.DisplayName })
            .ToList();
    }

    public class IngredientRow
    {
        public IngredientDto Ingredient { get; set; }
        public string SupplierName { get; set; }
    }
}
