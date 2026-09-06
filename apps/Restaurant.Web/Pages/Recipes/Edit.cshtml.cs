using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Restaurant.Inventory.Dtos.IngredientDtos;
using Restaurant.Inventory.Services;
using Restaurant.Products.Services;
using Restaurant.Recipes.Dtos;
using Restaurant.Recipes.Services;
using Restaurant.Shared.Samples;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;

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

    public List<SelectListItem> OrganizationUnitItems { get; set; } = new();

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

    /// <summary>bkz. REST-202/203 - reçetenin çıktısı satılan bir ürün varyantıysa dolu. OutputIngredientDefinitionId ile en fazla biri dolu olabilir.</summary>
    public Guid? OutputProductVariantId { get; set; }

    public string Name { get; set; }

    public string Description { get; set; }

    public decimal PortionSize { get; set; } = 1;

    public string PortionUnit { get; set; } = "pcs";

    public List<CreateRecipeItemDto> Items { get; set; } = new();

    public List<CreateRecipeSubRecipeDto> SubRecipes { get; set; } = new();

    /// <summary>bkz. REST-175 - bu reçete üretildiğinde stoğa girecek ara ürün (opsiyonel).</summary>
    public Guid? OutputIngredientDefinitionId { get; set; }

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

            OutputProductVariantId = recipe.OutputProductVariantId;
            Name = recipe.Name;
            Description = recipe.Description;
            PortionSize = recipe.PortionSize;
            PortionUnit = recipe.PortionUnit;
            OutputIngredientDefinitionId = recipe.OutputIngredientDefinitionId;

            Items = recipe.Items
                .OrderBy(i => i.DisplayOrder)
                .Select(i => new CreateRecipeItemDto
                {
                    IngredientDefinitionId = i.IngredientDefinitionId,
                    Quantity = i.Quantity,
                    UnitCode = i.UnitCode,
                    Notes = i.Notes,
                    DisplayOrder = i.DisplayOrder
                })
                .ToList();

            SubRecipes = recipe.SubRecipes
                .OrderBy(sr => sr.DisplayOrder)
                .Select(sr => new CreateRecipeSubRecipeDto
                {
                    SubRecipeId = sr.SubRecipeId,
                    Quantity = sr.Quantity,
                    Notes = sr.Notes,
                    DisplayOrder = sr.DisplayOrder
                })
                .ToList();

            ExistingScopeDisplayName = recipe.OrganizationUnitIds.Any()
                ? string.Join(", ", recipe.OrganizationUnitNames)
                : null;

            Cost = await TryCalculateCostAsync(Id!.Value);
        }

        if (Items.Count == 0)
        {
            Items.Add(new CreateRecipeItemDto());
        }

        return Page();
    }

    private async Task<RecipeCostDto> TryCalculateCostAsync(Guid id)
    {
        try
        {
            return await _recipeAppService.CalculateCostAsync(id);
        }
        catch (BusinessException)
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

        OrganizationUnitItems = organizationUnitContext.AccessibleOrganizationUnits
            .Select(ou => new SelectListItem { Value = ou.Id.ToString(), Text = ou.DisplayName })
            .ToList();

        var recipes = await _recipeAppService.GetListAsync(new GetRecipeListDto { MaxResultCount = 1000 });
        SubrecipeItems = recipes.Items
            .Where(r => !Id.HasValue || r.Id != Id.Value)
            .Select(r => new SelectListItem
            {
                Value = r.Id.ToString(),
                // bkz. REST-202: stoklanan/phantom ayrımı artık bir alt reçete satırında değil,
                // seçilen reçetenin KENDİ çıktısında - kullanıcıya bilgi amaçlı gösteriliyor.
                Text = r.OutputIngredientDefinitionId.HasValue
                    ? $"{r.Name} ({L["StockTracked"]}: {r.OutputIngredientDefinitionName})"
                    : r.Name
            })
            .ToList();
    }
}
