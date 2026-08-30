using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Shared.Onboarding;

/// <summary>
/// Kiracının kullanıcıya gösterilecek adını sağlayan servis. Bu, wizard'ın kiracıya özel adını göstermek için kullanılır.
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
