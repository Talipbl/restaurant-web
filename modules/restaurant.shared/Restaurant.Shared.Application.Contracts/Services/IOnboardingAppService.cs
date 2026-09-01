using System.Threading.Tasks;
using Restaurant.Shared.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Shared.Services
{
    /// <summary>
    /// Onboarding wizard'ının tüm adımlarını yöneten servis. Wizard'ın durumunu ve adımını döndürür, adımları kaydeder ve ilerletir.
    /// Onboarding tamamlandığında, <c>onboarding_pending</c> claim'i düşer ve kullanıcı normal uygulamaya yönlendirilir.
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
