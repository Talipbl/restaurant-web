using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Restaurant.Inventory.Dtos.IngredientDtos;
using Restaurant.Inventory.Services;
using Restaurant.Products.Dtos;
using Restaurant.Products.Services;
using Restaurant.Shared.Samples;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Restaurant.Products.Web.Pages.Products;

public class IndexModel : ProductPageModel
{
    public List<SelectListItem> CategoryItems { get; set; } = new();

    public List<CategoryRow> CategoryRows { get; set; } = new();

    public List<SelectListItem> OrganizationUnitItems { get; set; } = new();

    /// <summary>bkz. REST-200 - StockMode=DirectStockLink seçildiğinde gösterilen stok kalemi seçici için.</summary>
    public List<IngredientDefinitionLookupDto> Ingredients { get; set; } = new();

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

    [BindProperty]
    public CreateProductDto NewProduct { get; set; } = new();

    [BindProperty]
    public UpdateProductDto EditingProduct { get; set; } = new();

    private readonly IProductCategoryAppService _categoryAppService;
    private readonly IOrganizationUnitContextAppService _organizationUnitContextAppService;
    private readonly IIngredientAppService _ingredientAppService;

    public IndexModel(
        IProductCategoryAppService categoryAppService,
        IOrganizationUnitContextAppService organizationUnitContextAppService,
        IIngredientAppService ingredientAppService)
    {
        _categoryAppService = categoryAppService;
        _organizationUnitContextAppService = organizationUnitContextAppService;
        _ingredientAppService = ingredientAppService;
    }

    public async Task OnGetAsync()
    {
        await LoadCategoryItemsAsync();
        await LoadOrganizationUnitItemsAsync();
        Ingredients = await _ingredientAppService.GetDefinitionLookupAsync();
    }

    private async Task LoadCategoryItemsAsync()
    {
        var result = await _categoryAppService.GetListAsync(new GetProductCategoryListInput
        {
            MaxResultCount = 1000,
            IsActive = true
        });

        var categories = result.Items.ToList();

        CategoryRows = BuildCategoryRows(categories);

        CategoryItems = categories
            .OrderBy(c => c.DisplayOrder)
            .ThenBy(c => c.Name)
            .Select(c => new SelectListItem
            {
                Value = c.Id.ToString(),
                Text = c.Name
            })
            .ToList();
    }

    private static List<CategoryRow> BuildCategoryRows(List<ProductCategoryDto> categories)
    {
        var childrenLookup = categories.ToLookup(c => c.ParentCategoryId);
        var rows = new List<CategoryRow>();

        void AddNodes(Guid? parentId, int level)
        {
            var children = childrenLookup[parentId]
                .OrderBy(c => c.DisplayOrder)
                .ThenBy(c => c.Name);

            foreach (var category in children)
            {
                rows.Add(new CategoryRow
                {
                    Category = category,
                    Level = level,
                    HasChildren = childrenLookup.Contains(category.Id)
                });

                AddNodes(category.Id, level + 1);
            }
        }

        AddNodes(null, 0);

        return rows;
    }

    public class CategoryRow
    {
        public ProductCategoryDto Category { get; set; }
        public int Level { get; set; }
        public bool HasChildren { get; set; }
    }

    private async Task LoadOrganizationUnitItemsAsync()
    {
        var context = await _organizationUnitContextAppService.GetAsync();

        OrganizationUnitItems = context.AccessibleOrganizationUnits
            .Select(ou => new SelectListItem
            {
                Value = ou.Id.ToString(),
                Text = ou.DisplayName
            })
            .ToList();
    }
}
