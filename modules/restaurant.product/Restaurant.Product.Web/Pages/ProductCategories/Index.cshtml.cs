using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Restaurant.Products.Dtos;
using Restaurant.Products.Services;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Restaurant.Products.Web.Pages.ProductCategories;

public class IndexModel : ProductPageModel
{
    public List<SelectListItem> ParentCategoryItems { get; set; } = new();

    [BindProperty]
    public CreateProductCategoryDto NewCategory { get; set; } = new();

    [BindProperty]
    public UpdateProductCategoryDto EditingCategory { get; set; } = new();

    private readonly IProductCategoryAppService _categoryAppService;

    public IndexModel(IProductCategoryAppService categoryAppService)
    {
        _categoryAppService = categoryAppService;
    }

    public async Task OnGetAsync()
    {
        await LoadParentCategoryItemsAsync();
    }

    private async Task LoadParentCategoryItemsAsync()
    {
        var result = await _categoryAppService.GetListAsync(new GetProductCategoryListInput
        {
            MaxResultCount = 1000
        });

        ParentCategoryItems = result.Items
            .OrderBy(c => c.DisplayOrder)
            .ThenBy(c => c.Name)
            .Select(c => new SelectListItem
            {
                Value = c.Id.ToString(),
                Text = c.Name
            })
            .ToList();
    }
}
