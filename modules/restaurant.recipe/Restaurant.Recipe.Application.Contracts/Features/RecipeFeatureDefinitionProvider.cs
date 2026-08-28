using Restaurant.Recipes.Localization;
using Volo.Abp.Features;
using Volo.Abp.Localization;
using Volo.Abp.Validation.StringValues;

namespace Restaurant.Recipes.Features;

public class RecipeFeatureDefinitionProvider : FeatureDefinitionProvider
{
    public override void Define(IFeatureDefinitionContext context)
    {
        var group = context.AddGroup(RecipeFeatures.GroupName, L("Feature:Recipe"));

        group.AddFeature(
            RecipeFeatures.GroupName,
            defaultValue: "true",
            displayName: L("Feature:Recipe"),
            valueType: new ToggleStringValueType());
    }

    private static LocalizableString L(string name)
    {
        return LocalizableString.Create<RecipeResource>(name);
    }
}
