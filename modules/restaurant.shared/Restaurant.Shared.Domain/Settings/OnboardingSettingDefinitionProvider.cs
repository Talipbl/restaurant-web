using Restaurant.Shared.Enums;
using Restaurant.Shared.Localization;
using Volo.Abp.Localization;
using Volo.Abp.Settings;

namespace Restaurant.Shared.Settings;

/// <summary>
/// bkz. REST-267. SharedSettingDefinitionProvider'dan AYRI tutuldu: onboarding ayarlarının
/// tamamı tek bir akışa ait ve <see cref="SettingDefinition.IsVisibleToClients"/> ayrımı burada
/// bir GÜVENLİK SINIRI - token ayarları istemciye açılırsa hash, /api/abp/application-configuration
/// yanıtıyla herkese sızar. Bu kuralın tek bir dosyada, gerekçesiyle birlikte durması isteniyor.
/// </summary>
public class OnboardingSettingDefinitionProvider : SettingDefinitionProvider
{
    public override void Define(ISettingDefinitionContext context)
    {
        // --- İstemciye AÇIK: wizard ve zorlama middleware'i bu ikisini okur. ---

        context.Add(
            new SettingDefinition(
                OnboardingSettings.Status,
                defaultValue: nameof(OnboardingStatus.NotStarted),
                displayName: L("Setting:OnboardingStatus"),
                isVisibleToClients: true
            )
        );

        context.Add(
            new SettingDefinition(
                OnboardingSettings.CurrentStep,
                defaultValue: nameof(OnboardingStep.Password),
                displayName: L("Setting:OnboardingCurrentStep"),
                isVisibleToClients: true
            )
        );

        // --- İstemciye KAPALI: bunların hiçbiri tarayıcıya ulaşmamalı. ---

        context.Add(
            new SettingDefinition(
                OnboardingSettings.InviteTokenHash,
                defaultValue: null,
                displayName: L("Setting:OnboardingInviteTokenHash"),
                isVisibleToClients: false
            )
        );

        context.Add(
            new SettingDefinition(
                OnboardingSettings.InviteExpiresAt,
                defaultValue: null,
                displayName: L("Setting:OnboardingInviteExpiresAt"),
                isVisibleToClients: false
            )
        );

        context.Add(
            new SettingDefinition(
                OnboardingSettings.InviteConsumedAt,
                defaultValue: null,
                displayName: L("Setting:OnboardingInviteConsumedAt"),
                isVisibleToClients: false
            )
        );
    }

    private static LocalizableString L(string name)
    {
        return LocalizableString.Create<SharedResource>(name);
    }
}
