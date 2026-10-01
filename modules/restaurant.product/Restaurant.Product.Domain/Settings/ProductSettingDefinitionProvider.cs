using Restaurant.Products.Localization;
using Volo.Abp.Localization;
using Volo.Abp.Settings;

namespace Restaurant.Products.Settings;

public class ProductSettingDefinitionProvider : SettingDefinitionProvider
{
    public override void Define(ISettingDefinitionContext context)
    {
        context.Add(
            new SettingDefinition(
                ProductSettings.MinimumProfitMarginPercentage,
                defaultValue: "20",
                displayName: L("Setting:MinimumProfitMarginPercentage"),
                isVisibleToClients: true
            )
        );

        context.Add(
            new SettingDefinition(
                ProductSettings.DefaultCurrency,
                defaultValue: "TRY",
                displayName: L("Setting:DefaultCurrency"),
                isVisibleToClients: true
            )
        );

        context.Add(
            new SettingDefinition(
                ProductSettings.DefaultTaxRatePercentage,
                defaultValue: "10",
                displayName: L("Setting:DefaultTaxRatePercentage"),
                isVisibleToClients: true
            )
        );
    }

    private static LocalizableString L(string name)
    {
        return LocalizableString.Create<ProductResource>(name);
    }
}
