using System;
using System.Threading.Tasks;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Settings;
using Volo.Abp.Domain.Services;
using Volo.Abp.SettingManagement;

namespace Restaurant.Shared.Onboarding;

/// <summary>
/// bkz. REST-275 - bu özellik devreye alınmadan ÖNCE zaten çalışan kiracıları wizard'dan muaf
/// tutar.
///
/// PROBLEM: <c>Shared.Onboarding.Status</c> ayarının varsayılanı <c>NotStarted</c>. Hiçbir şey
/// yapılmazsa, zorlama açıldığı anda halihazırda çalışan TÜM kiracılar wizard'a kilitlenir.
///
/// AYIRT EDİCİ ÖLÇÜT: ayarın YAZILMIŞ olup olmaması.
/// * Ayar hiç yazılmamış → kiracı bu özellikten ÖNCE oluşmuş → <c>Completed</c> yazılır.
/// * Ayar yazılmış (NotStarted / InProgress / Completed) → kiracı yeni dünyada doğmuş → DOKUNULMAZ.
///
/// Bu ölçütün çalışması için yeni kiracıların davet üretilirken <c>NotStarted</c> ile
/// İŞARETLENMESİ gerekiyor; bunu <see cref="OnboardingTokenManager.IssueForInviteAsync"/>
/// yapıyor. İki parça birlikte anlamlı: biri olmadan diğeri yanlış kiracıyı muaf tutar.
///
/// Bu servis bilinçli olarak bir <c>IDataSeedContributor</c> DEĞİL: veri tohumlayıcıları yeni
/// bir kiracı oluşturulurken de çalışır ve o durumda yepyeni kiracıyı "kurulumu tamamlanmış"
/// diye işaretlerdi - yani özelliği sessizce tamamen devre dışı bırakırdı. Yalnızca
/// <c>--migrate-database</c> akışından çağrılır.
/// </summary>
public class OnboardingStatusBackfiller : DomainService
{
    private readonly ISettingManager _settingManager;

    public OnboardingStatusBackfiller(ISettingManager settingManager)
    {
        _settingManager = settingManager;
    }

    /// <summary>
    /// Kiracıyı, ancak onboarding durumu HİÇ yazılmamışsa muaf tutar.
    /// </summary>
    /// <returns>Muafiyet yazıldıysa true; kiracıya dokunulmadıysa false.</returns>
    public virtual async Task<bool> BackfillAsync(Guid tenantId)
    {
        var status = await _settingManager.GetOrNullForTenantAsync(
            OnboardingSettings.Status, tenantId, fallback: false);

        // Idempotenlik ve güvenlik aynı kontrolden geliyor: ikinci çalıştırmada da, devam eden
        // bir onboarding'de de değer YAZILMIŞ olduğu için buradan geri dönülür.
        if (status != null)
        {
            return false;
        }

        await _settingManager.SetForTenantAsync(
            tenantId, OnboardingSettings.Status, nameof(OnboardingStatus.Completed));

        return true;
    }
}
