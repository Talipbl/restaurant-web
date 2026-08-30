using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Shared.Onboarding;

/// <summary>
/// bkz. REST-270 - wizard'ın ön-doldurabilmesi için kiracının görünen adı.
///
/// <c>Tenant.DisplayName</c> AbpTenants tablosunda yaşıyor ve Shared modülü TenantManagement'a
/// bağımlı DEĞİL. Yalnızca bir alan için modüller arası bağımlılık büyütmek yerine
/// IOpenOrderCountProvider İLE AYNI desen kullanıldı: arayüz burada, gerçek uygulaması host'ta.
/// </summary>
public interface IOnboardingTenantInfoProvider
{
    /// <summary>Kiracının kullanıcıya gösterilecek adı. Bulunamazsa null.</summary>
    Task<string?> GetDisplayNameAsync();
}

/// <summary>
/// Host bir uygulama sağlamadığında (ör. modül testleri) wizard'ın çökmemesi için nötr davranış:
/// görünen ad bilinmiyor, kullanıcı alanı kendisi doldurur.
/// </summary>
public class NullOnboardingTenantInfoProvider : IOnboardingTenantInfoProvider, ITransientDependency
{
    public Task<string?> GetDisplayNameAsync()
    {
        return Task.FromResult<string?>(null);
    }
}
