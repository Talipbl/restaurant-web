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
     * RECIPE APP SERVICE
     * ======================================== */
    public const string InvalidUnit = "Recipe:InvalidUnit";
    public const string OrganizationUnitNotFound = "Recipe:OrganizationUnitNotFound";
    public const string DuplicateActiveRecipeForScope = "Recipe:DuplicateActiveRecipeForScope";
    public const string InvalidIngredients = "Recipe:InvalidIngredients";
    public const string IngredientNotStockedInCurrentBranch = "Recipe:IngredientNotStockedInCurrentBranch";
    public const string InactiveIngredient = "Recipe:InactiveIngredient";
    public const string IngredientDefinitionNotFound = "Recipe:IngredientDefinitionNotFound";
    public const string CannotSyncBranchSpecificRecipeCost = "Recipe:CannotSyncBranchSpecificRecipeCost";
}
