using Restaurant.Inventory.Localization;
using Volo.Abp.Features;
using Volo.Abp.Localization;
using Volo.Abp.Validation.StringValues;

namespace Restaurant.Inventory.Features;

public class InventoryFeatureDefinitionProvider : FeatureDefinitionProvider
{
    public override void Define(IFeatureDefinitionContext context)
    {
        var group = context.AddGroup(InventoryFeatures.GroupName, L("Feature:Inventory"));

        var inventory = group.AddFeature(
            InventoryFeatures.GroupName,
            defaultValue: "true",
            displayName: L("Feature:Inventory"),
            valueType: new ToggleStringValueType());

        // Procurement, Inventory'nin altında görünür ve Inventory kapatılınca UI'da seçilemez.
        // Fiili zorlama AppService tarafında yapılır.
        inventory.CreateChild(
            InventoryFeatures.Procurement.Default,
            defaultValue: "true",
            displayName: L("Feature:Procurement"),
            valueType: new ToggleStringValueType());
    }

    private static LocalizableString L(string name)
    {
        return LocalizableString.Create<InventoryResource>(name);
    }
}
