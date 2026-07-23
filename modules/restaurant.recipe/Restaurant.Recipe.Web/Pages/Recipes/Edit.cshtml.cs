using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Restaurant.Inventory.DTOs;
using Restaurant.Inventory.Services;
using Restaurant.Products.Services;
using Restaurant.Recipes.Dtos;
using Restaurant.Recipes.Services;
using Restaurant.Shared.Samples;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Restaurant.Recipes.Web.Pages.Recipes;

public class EditModel : RecipePageModel
{
    [BindProperty(SupportsGet = true)]
    public Guid? Id { get; set; }

    public bool IsEditMode => Id.HasValue;

    public List<SelectListItem> ProductItems { get; set; } = new();

    public List<IngredientDefinitionLookupDto> Ingredients { get; set; } = new();

    public Guid? CurrentOrganizationUnitId { get; set; }

    public string CurrentOrganizationUnitDisplayName { get; set; }

    /// <summary>
    /// Düzenleme modunda mevcut reçetenin kapsamını salt-okunur göstermek için.
    /// </summary>
    public string ExistingScopeDisplayName { get; set; }

    public List<SelectListItem> UnitItems { get; } = new()
    {
        new SelectListItem("Kilogram (kg)", "kg"),
        new SelectListItem("Gram (g)", "g"),
        new SelectListItem("Litre (lt)", "lt"),
        new SelectListItem("Mililitre (ml)", "ml"),
        new SelectListItem("Adet (pcs)", "pcs")
    };

    public List<SelectListItem> SubrecipeItems { get; set; } = new();

    public RecipeCostDto Cost { get; set; }

    [BindProperty]
    public Guid ProductId { get; set; }

    [BindProperty]
    public string Name { get; set; }

    [BindProperty]
    public string Description { get; set; }

    [BindProperty]
    public decimal PortionSize { get; set; } = 1;

    [BindProperty]
    public string PortionUnit { get; set; } = "pcs";

    [BindProperty]
    public List<CreateRecipeItemDto> Items { get; set; } = new();

    [BindProperty]
    public List<Guid> SubrecipeIds { get; set; } = new();

    /// <summary>
    /// Yalnızca oluşturma sırasında kullanılır (kapsam oluşturulduktan sonra değiştirilemez).
    /// İşaretlenirse reçete o anki şubeye özel olur; boşsa tenant geneli (herkese açık) olur.
    /// </summary>
    [BindProperty]
    public bool IsBranchSpecific { get; set; }

    private readonly IRecipeAppService _recipeAppService;
    private readonly IProductsAppService _productsAppService;
    private readonly IIngredientAppService _ingredientAppService;
    private readonly IOrganizationUnitContextAppService _organizationUnitContextAppService;

    public EditModel(
        IRecipeAppService recipeAppService,
        IProductsAppService productsAppService,
        IIngredientAppService ingredientAppService,
        IOrganizationUnitContextAppService organizationUnitContextAppService)
    {
        _recipeAppService = recipeAppService;
        _productsAppService = productsAppService;
        _ingredientAppService = ingredientAppService;
        _organizationUnitContextAppService = organizationUnitContextAppService;
    }

    public async Task<IActionResult> OnGetAsync()
    {
        await LoadLookupsAsync();

        if (IsEditMode)
        {
            var recipe = await _recipeAppService.GetAsync(Id!.Value);

            ProductId = recipe.ProductId;
            Name = recipe.Name;
            Description = recipe.Description;
            PortionSize = recipe.PortionSize;
            PortionUnit = recipe.PortionUnit;

            Items = recipe.Items
                .OrderBy(i => i.DisplayOrder)
                .Select(i => new CreateRecipeItemDto
                {
                    IngredientId = i.IngredientId,
                    Quantity = i.Quantity,
                    UnitCode = i.UnitCode,
                    Notes = i.Notes,
                    DisplayOrder = i.DisplayOrder
                })
                .ToList();

            SubrecipeIds = recipe.Subrecipes?.Select(sr => sr.Id).ToList() ?? new List<Guid>();

            ExistingScopeDisplayName = recipe.OrganizationUnitId.HasValue && recipe.OrganizationUnitId != Guid.Empty
                ? recipe.OrganizationUnitName ?? recipe.OrganizationUnitId.ToString()
                : null;

            Cost = await TryCalculateCostAsync(Id!.Value);
        }

        if (Items.Count == 0)
        {
            Items.Add(new CreateRecipeItemDto());
        }

        return Page();
    }

    public async Task<IActionResult> OnPostSaveAsync()
    {
        Items = (Items ?? new List<CreateRecipeItemDto>())
            .Where(i => i.IngredientId != Guid.Empty)
            .ToList();

        ModelState.Clear();

        if (ProductId == Guid.Empty)
        {
            ModelState.AddModelError(string.Empty, L["ProductIsRequired"]);
        }

        if (PortionSize <= 0)
        {
            ModelState.AddModelError(string.Empty, L["PortionSizeMustBeGreaterThanZero"]);
        }

        if (Items.Count == 0)
        {
            ModelState.AddModelError(string.Empty, L["AtLeastOneIngredientRequired"]);
        }

        if (!ModelState.IsValid)
        {
            await LoadLookupsAsync();
            if (IsEditMode)
            {
                Cost = await TryCalculateCostAsync(Id!.Value);
            }
            Response.Headers["X-Validation-Failed"] = "true";
            return Page();
        }

        if (IsEditMode)
        {
            await _recipeAppService.UpdateAsync(Id!.Value, new UpdateRecipeDto
            {
                Name = Name,
                Description = Description,
                PortionSize = PortionSize,
                PortionUnit = PortionUnit,
                Items = Items,
                SubrecipeIds = SubrecipeIds ?? new List<Guid>()
            });
        }
        else
        {
            Guid? organizationUnitId = null;
            if (IsBranchSpecific)
            {
                var context = await _organizationUnitContextAppService.GetAsync();
                organizationUnitId = context.CurrentOrganizationUnitId;
            }

            await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                ProductId = ProductId,
                Name = Name,
                Description = Description,
                PortionSize = PortionSize,
                PortionUnit = PortionUnit,
                Items = Items,
                SubrecipeIds = SubrecipeIds ?? new List<Guid>(),
                OrganizationUnitId = organizationUnitId
            });
        }

        return RedirectToPage("./Index");
    }

    public async Task<IActionResult> OnPostUpdateProductCostAsync(Guid id)
    {
        await _recipeAppService.UpdateProductCostFromRecipeAsync(id);
        return RedirectToPage(new { Id = id });
    }

    private async Task<RecipeCostDto> TryCalculateCostAsync(Guid id)
    {
        try
        {
            return await _recipeAppService.CalculateCostAsync(id);
        }
        catch (Volo.Abp.BusinessException)
        {
            return null;
        }
    }

    private async Task LoadLookupsAsync()
    {
        var products = await _productsAppService.GetLookupAsync();
        ProductItems = products
            .Select(p => new SelectListItem { Value = p.Id.ToString(), Text = p.Name })
            .ToList();

        Ingredients = await _ingredientAppService.GetDefinitionLookupAsync();

        var organizationUnitContext = await _organizationUnitContextAppService.GetAsync();
        CurrentOrganizationUnitId = organizationUnitContext.CurrentOrganizationUnitId;
        CurrentOrganizationUnitDisplayName = organizationUnitContext.CurrentOrganizationUnitDisplayName;

        var recipes = await _recipeAppService.GetListAsync(new GetRecipeListDto { MaxResultCount = 1000 });
        SubrecipeItems = recipes.Items
            .Where(r => !Id.HasValue || r.Id != Id.Value)
            .Select(r => new SelectListItem { Value = r.Id.ToString(), Text = r.Name })
            .ToList();
    }
}
