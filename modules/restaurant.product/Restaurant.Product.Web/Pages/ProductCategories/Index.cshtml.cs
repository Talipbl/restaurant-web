using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Restaurant.Products.Dtos;
using Restaurant.Products.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Restaurant.Products.Web.Pages.ProductCategories;

public class IndexModel : ProductPageModel
{
    public List<ProductCategoryDto> Categories { get; set; } = new();

    public List<CategoryRow> CategoryRows { get; set; } = new();

    public List<SelectListItem> ParentCategoryItems { get; set; } = new();

    [BindProperty(SupportsGet = true)]
    public string Filter { get; set; }

    [BindProperty(SupportsGet = true)]
    public Guid? FilterParentCategoryId { get; set; }

    [BindProperty(SupportsGet = true)]
    public bool? FilterIsActive { get; set; }

    public bool IsFiltering =>
        !string.IsNullOrWhiteSpace(Filter) ||
        FilterParentCategoryId.HasValue ||
        FilterIsActive.HasValue;

    [BindProperty]
    public CreateProductCategoryDto NewCategory { get; set; } = new();

    [BindProperty]
    public Guid EditingCategoryId { get; set; }

    [BindProperty]
    public UpdateProductCategoryDto EditingCategory { get; set; } = new();

    private readonly IProductCategoryAppService _categoryAppService;

    public IndexModel(IProductCategoryAppService categoryAppService)
    {
        _categoryAppService = categoryAppService;
    }

    public async Task OnGetAsync()
    {
        await LoadCategoriesAsync();
    }

    public async Task<IActionResult> OnPostCreateAsync()
    {
        ModelState.Clear();
        if (!TryValidateModel(NewCategory, nameof(NewCategory)))
        {
            await LoadCategoriesAsync();
            return Page();
        }

        await _categoryAppService.CreateAsync(NewCategory);
        return RedirectToPage(new { Filter, FilterParentCategoryId, FilterIsActive });
    }

    public async Task<IActionResult> OnPostUpdateAsync()
    {
        ModelState.Clear();
        if (!TryValidateModel(EditingCategory, nameof(EditingCategory)))
        {
            await LoadCategoriesAsync();
            return Page();
        }

        await _categoryAppService.UpdateAsync(EditingCategoryId, EditingCategory);
        return RedirectToPage(new { Filter, FilterParentCategoryId, FilterIsActive });
    }

    public async Task<IActionResult> OnPostDeleteAsync(Guid id)
    {
        await _categoryAppService.DeleteAsync(id);
        return RedirectToPage(new { Filter, FilterParentCategoryId, FilterIsActive });
    }

    public async Task<IActionResult> OnPostActivateAsync(Guid id)
    {
        await _categoryAppService.ActivateAsync(id);
        return RedirectToPage(new { Filter, FilterParentCategoryId, FilterIsActive });
    }

    public async Task<IActionResult> OnPostDeactivateAsync(Guid id)
    {
        await _categoryAppService.DeactivateAsync(id);
        return RedirectToPage(new { Filter, FilterParentCategoryId, FilterIsActive });
    }

    private async Task LoadCategoriesAsync()
    {
        var allResult = await _categoryAppService.GetListAsync(new GetProductCategoryListInput
        {
            MaxResultCount = 1000
        });

        var allCategories = allResult.Items.ToList();

        ParentCategoryItems = allCategories
            .Select(c => new SelectListItem
            {
                Value = c.Id.ToString(),
                Text = c.Name
            })
            .ToList();

        if (IsFiltering)
        {
            var filteredResult = await _categoryAppService.GetListAsync(new GetProductCategoryListInput
            {
                MaxResultCount = 1000,
                Filter = Filter,
                ParentCategoryId = FilterParentCategoryId,
                IsActive = FilterIsActive
            });

            Categories = filteredResult.Items.ToList();
            CategoryRows = Categories
                .Select(c => new CategoryRow { Category = c, Level = 0, HasChildren = false })
                .ToList();
        }
        else
        {
            Categories = allCategories;
            CategoryRows = BuildCategoryRows(allCategories);
        }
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
}
