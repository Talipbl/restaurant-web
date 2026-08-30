using System.Threading.Tasks;
using Restaurant.Shared.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Shared.Services
{
    /// <summary>
    /// bkz. REST-270 - ilk kurulum wizard'ının tüm iş mantığı.
    ///
    /// UI bilinçli olarak İNCE tutuluyor: ilk sürüm Razor ile yapılsa da React'e geçişte
    /// (FED-155) yalnızca görsel katman değişsin. Adım sırası, doğrulama ve "bitirilebilir mi"
    /// kararı istemciye bırakılmaz.
    ///
    /// Her adım İDEMPOTENT'tir ve verisini doğrudan hedefine yazar (Identity, TenantProfile,
    /// ayar, UserPin, OU). Wizard yarıda kalsa da yazılan veri geçerli kalır;
    /// <c>CurrentStep</c> yalnızca "nerede kalındı" bilgisidir.
    ///
    /// Tüm uçlar, onboarding tamamlandıktan sonra reddedilir.
    /// </summary>
    public interface IOnboardingAppService : IApplicationService
    {
        /// <summary>Wizard'ın ihtiyaç duyduğu her şey: durum, adım, ön-dolu değerler, girilmiş veriler.</summary>
        Task<OnboardingStateDto> GetStateAsync();

        Task<OnboardingStateDto> SetPasswordAsync(SetOnboardingPasswordDto input);

        Task<OnboardingStateDto> SaveContactAsync(UpdateTenantProfileContactDto input);

        Task<OnboardingStateDto> SaveBusinessAsync(SaveOnboardingBusinessDto input);

        Task<OnboardingStateDto> AcceptTermsAsync(AcceptTermsDto input);

        Task<OnboardingStateDto> SetPinAsync(SetInitialPinDto input);

        /// <summary>İlk şubeyi oluşturur ve wizard'ı ilerletir.</summary>
        Task<OnboardingStateDto> CreateFirstBranchAsync(CreateFirstBranchDto input);

        /// <summary>Şube adımını atlar. Tek şubeli işletmeler bunu sonradan da yapabilir.</summary>
        Task<OnboardingStateDto> SkipBranchAsync();

        /// <summary>
        /// Wizard'ı bitirir: durum <c>Completed</c> olur, bekleyen davet iptal edilir ve
        /// <c>onboarding_pending</c> claim'i bir sonraki istekte kendiliğinden düşer.
        /// Zorunlu adımlar eksikse reddedilir.
        /// </summary>
        Task<OnboardingStateDto> CompleteAsync();
    }
}
