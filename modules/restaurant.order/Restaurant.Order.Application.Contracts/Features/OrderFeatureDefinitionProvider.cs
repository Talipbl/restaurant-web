using Restaurant.Order.Localization;
using Volo.Abp.Features;
using Volo.Abp.Localization;
using Volo.Abp.Validation.StringValues;

namespace Restaurant.Order.Features;

public class OrderFeatureDefinitionProvider : FeatureDefinitionProvider
{
    public override void Define(IFeatureDefinitionContext context)
    {
        var group = context.AddGroup(OrderFeatures.GroupName, L("Feature:Order"));

        group.AddFeature(
            OrderFeatures.GroupName,
            defaultValue: "true",
            displayName: L("Feature:Order"),
            valueType: new ToggleStringValueType());
    }

    private static LocalizableString L(string name)
    {
        return LocalizableString.Create<OrderResource>(name);
    }
}
