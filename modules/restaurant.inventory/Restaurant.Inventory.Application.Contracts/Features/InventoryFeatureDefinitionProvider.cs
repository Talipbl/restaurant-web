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

        // bkz. REST-260 kararı - Procurement, Inventory'nin ÇOCUĞU: host ekranında Inventory'nin
        // altında görünür ve Inventory kapatılınca UI'da seçilemez hale gelir. CreateChild bunu
        // yalnızca UI seviyesinde sağlar - fiili zorlama (AppService reddi) REST-261'de yapılacak.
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
