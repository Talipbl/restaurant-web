namespace Restaurant.Recipes;

public static class RecipeErrorCodes
{
    /* ========================================
     * RECIPE MANAGER
     * ======================================== */
    public const string IngredientCostNotProvided = "Recipe:IngredientCostNotProvided";
    public const string MixedCurrency = "Recipe:MixedCurrency";
    public const string InvalidWastePercentage = "Recipe:InvalidWastePercentage";
    public const string NoItems = "Recipe:NoItems";
    public const string InvalidPortionSize = "Recipe:InvalidPortionSize";
    public const string DuplicateIngredients = "Recipe:DuplicateIngredients";
    public const string DuplicateSubrecipes = "Recipe:DuplicateSubrecipes";

    /* ========================================
     * SUB-RECIPE (REST-174)
     * ======================================== */
    public const string CircularSubRecipeReference = "Recipe:CircularSubRecipeReference";
    public const string SubRecipeDepthExceeded = "Recipe:SubRecipeDepthExceeded";
    public const string StockTrackedSubRecipeRequiresIngredientDefinition = "Recipe:StockTrackedSubRecipeRequiresIngredientDefinition";
    public const string StockTrackedSubRecipeRequiresUnitCode = "Recipe:StockTrackedSubRecipeRequiresUnitCode";
    public const string PhantomSubRecipeCannotHaveIngredientDefinition = "Recipe:PhantomSubRecipeCannotHaveIngredientDefinition";
    public const string SubRecipeNotFound = "Recipe:SubRecipeNotFound";
    public const string RecipeUsedAsSubRecipe = "Recipe:RecipeUsedAsSubRecipe";

    /* ========================================
     * OUTPUT INGREDIENT DEFINITION (REST-175 - üretim/prep için ara ürün eşlemesi)
     * ======================================== */
    public const string OutputIngredientDefinitionNotFound = "Recipe:OutputIngredientDefinitionNotFound";
    public const string OutputUnitIncompatible = "Recipe:OutputUnitIncompatible";
    public const string SubRecipeMissingOutputIngredientDefinition = "Recipe:SubRecipeMissingOutputIngredientDefinition";
    public const string SubRecipeIngredientDefinitionMismatch = "Recipe:SubRecipeIngredientDefinitionMismatch";

    /* ========================================
     * RECIPE APP SERVICE
     * ======================================== */
    public const string InvalidUnit = "Recipe:InvalidUnit";
    public const string OrganizationUnitNotFound = "Recipe:OrganizationUnitNotFound";
    public const string DuplicateActiveRecipeForScope = "Recipe:DuplicateActiveRecipeForScope";
    public const string InvalidIngredients = "Recipe:InvalidIngredients";
    public const string IngredientNotStockedInCurrentBranch = "Recipe:IngredientNotStockedInCurrentBranch";
    public const string InactiveIngredient = "Recipe:InactiveIngredient";
    public const string IngredientDefinitionNotFound = "Recipe:IngredientDefinitionNotFound";
}
