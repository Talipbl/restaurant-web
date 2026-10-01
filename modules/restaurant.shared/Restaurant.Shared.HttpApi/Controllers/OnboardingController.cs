using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Services;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Shared.Controllers
{
    /// <summary>
    /// İlk kurulum wizard'ı için uçlar.
    /// Route öneki sabittir.
    /// </summary>
    [Area(SharedRemoteServiceConsts.ModuleName)]
    [Authorize]
    [RemoteService(Name = SharedRemoteServiceConsts.RemoteServiceName)]
    [Route("api/onboarding")]
    public class OnboardingController : AbpControllerBase, IOnboardingAppService
    {
        private readonly IOnboardingAppService _onboardingAppService;

        public OnboardingController(IOnboardingAppService onboardingAppService)
        {
            _onboardingAppService = onboardingAppService;
        }

        [HttpGet("state")]
        public Task<OnboardingStateDto> GetStateAsync()
        {
            return _onboardingAppService.GetStateAsync();
        }

        [HttpPost("password")]
        public Task<OnboardingStateDto> SetPasswordAsync(SetOnboardingPasswordDto input)
        {
            return _onboardingAppService.SetPasswordAsync(input);
        }

        [HttpPost("contact")]
        public Task<OnboardingStateDto> SaveContactAsync(UpdateTenantProfileContactDto input)
        {
            return _onboardingAppService.SaveContactAsync(input);
        }

        [HttpPost("business")]
        public Task<OnboardingStateDto> SaveBusinessAsync(SaveOnboardingBusinessDto input)
        {
            return _onboardingAppService.SaveBusinessAsync(input);
        }

        [HttpPost("terms")]
        public Task<OnboardingStateDto> AcceptTermsAsync(AcceptTermsDto input)
        {
            return _onboardingAppService.AcceptTermsAsync(input);
        }

        [HttpPost("pin")]
        public Task<OnboardingStateDto> SetPinAsync(SetInitialPinDto input)
        {
            return _onboardingAppService.SetPinAsync(input);
        }

        [HttpPost("branch")]
        public Task<OnboardingStateDto> CreateFirstBranchAsync(CreateFirstBranchDto input)
        {
            return _onboardingAppService.CreateFirstBranchAsync(input);
        }

        [HttpPost("branch/skip")]
        public Task<OnboardingStateDto> SkipBranchAsync()
        {
            return _onboardingAppService.SkipBranchAsync();
        }

        [HttpPost("complete")]
        public Task<OnboardingStateDto> CompleteAsync()
        {
            return _onboardingAppService.CompleteAsync();
        }
    }
}
