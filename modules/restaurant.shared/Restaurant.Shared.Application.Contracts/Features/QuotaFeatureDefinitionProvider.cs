using Restaurant.Shared.Localization;
using Volo.Abp.Features;
using Volo.Abp.Localization;
using Volo.Abp.Validation.StringValues;

namespace Restaurant.Shared.Features;

/// <summary>
/// Kota özelliklerinin tanımını sağlar.
/// </summary>
public class QuotaFeatureDefinitionProvider : FeatureDefinitionProvider
{
    public override void Define(IFeatureDefinitionContext context)
    {
        var group = context.AddGroup(QuotaFeatures.GroupName, L("Feature:Quotas"));

        // Özelliklerin değer türünü tanımlayın. Bu örnekte, sayısal değerleri temsil eden bir FreeTextStringValueType kullanıyoruz.
        var numericValueType = new FreeTextStringValueType(new NumericValueValidator(QuotaFeatures.Unlimited, int.MaxValue));

        group.AddFeature(
            QuotaFeatures.MaxOrganizationUnits,
            defaultValue: "-1",
            displayName: L("Feature:Quotas.MaxOrganizationUnits"),
            valueType: numericValueType);

        group.AddFeature(
            QuotaFeatures.MaxUsers,
            defaultValue: "-1",
            displayName: L("Feature:Quotas.MaxUsers"),
            valueType: numericValueType);

        group.AddFeature(
            QuotaFeatures.MaxProducts,
            defaultValue: "-1",
            displayName: L("Feature:Quotas.MaxProducts"),
            valueType: numericValueType);
    }

    private static LocalizableString L(string name)
    {
        return LocalizableString.Create<SharedResource>(name);
    }
}
