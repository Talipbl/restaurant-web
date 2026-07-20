using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Restaurant.Products.Dtos;
using Restaurant.Products.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Restaurant.Products.Web.Pages.Products;

public class IndexModel : ProductPageModel
{
    public List<ProductDto> Products { get; set; } = new();

    public List<SelectListItem> CategoryItems { get; set; } = new();

    public List<SelectListItem> UnitItems { get; } = new()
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
    public Guid? FilterCategoryId { get; set; }

    [BindProperty(SupportsGet = true)]
    public bool? FilterIsActive { get; set; }

    [BindProperty(SupportsGet = true)]
    public bool? FilterIsAvailableInMenu { get; set; }

    [BindProperty]
    public CreateProductDto NewProduct { get; set; } = new();

    [BindProperty]
    public Guid EditingProductId { get; set; }

    [BindProperty]
    public UpdateProductDto EditingProduct { get; set; } = new();

    private readonly IProductsAppService _productsAppService;
    private readonly IProductCategoryAppService _categoryAppService;

    public IndexModel(IProductsAppService productsAppService, IProductCategoryAppService categoryAppService)
    {
        _productsAppService = productsAppService;
        _categoryAppService = categoryAppService;
    }

    public async Task OnGetAsync()
    {
        await LoadProductsAsync();
        await LoadCategoryItemsAsync();
    }

    public async Task<IActionResult> OnPostCreateAsync()
    {
        ModelState.Clear();
        if (!TryValidateModel(NewProduct, nameof(NewProduct)))
        {
            await LoadProductsAsync();
            await LoadCategoryItemsAsync();
            return Page();
        }

        await _productsAppService.CreateAsync(NewProduct);
        return RedirectToPage(new { Filter, FilterCategoryId, FilterIsActive, FilterIsAvailableInMenu });
    }

    public async Task<IActionResult> OnPostUpdateAsync()
    {
        ModelState.Clear();
        if (!TryValidateModel(EditingProduct, nameof(EditingProduct)))
        {
            await LoadProductsAsync();
            await LoadCategoryItemsAsync();
            return Page();
        }

        await _productsAppService.UpdateAsync(EditingProductId, EditingProduct);
        return RedirectToPage(new { Filter, FilterCategoryId, FilterIsActive, FilterIsAvailableInMenu });
    }

    public async Task<IActionResult> OnPostDeleteAsync(Guid id)
    {
        await _productsAppService.DeleteAsync(id);
        return RedirectToPage(new { Filter, FilterCategoryId, FilterIsActive, FilterIsAvailableInMenu });
    }

    public async Task<IActionResult> OnPostActivateAsync(Guid id)
    {
        await _productsAppService.ActivateAsync(id);
        return RedirectToPage(new { Filter, FilterCategoryId, FilterIsActive, FilterIsAvailableInMenu });
    }

    public async Task<IActionResult> OnPostDeactivateAsync(Guid id)
    {
        await _productsAppService.DeactivateAsync(id);
        return RedirectToPage(new { Filter, FilterCategoryId, FilterIsActive, FilterIsAvailableInMenu });
    }

    private async Task LoadProductsAsync()
    {
        var result = await _productsAppService.GetListAsync(new GetProductListInput
        {
            MaxResultCount = 1000,
            Filter = Filter,
            CategoryId = FilterCategoryId,
            IsActive = FilterIsActive,
            IsAvailableInMenu = FilterIsAvailableInMenu
        });

        Products = result.Items.ToList();
    }

    private async Task LoadCategoryItemsAsync()
    {
        var categories = await _categoryAppService.GetLookupAsync();

        CategoryItems = categories
            .Select(c => new SelectListItem
            {
                Value = c.Id.ToString(),
                Text = c.Name
            })
            .ToList();
    }
}
