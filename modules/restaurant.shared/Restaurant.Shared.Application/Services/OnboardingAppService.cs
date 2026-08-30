using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using Restaurant.Shared.Security;
using Restaurant.Shared.Services;
using Restaurant.Shared.Settings;
using Volo.Abp;
using Volo.Abp.Authorization;
using Volo.Abp.Identity;
using Microsoft.Extensions.Logging;
using Volo.Abp.SettingManagement;
using Volo.Abp.Settings;
using Volo.Abp.Timing;
using Volo.Abp.Users;

namespace Restaurant.Shared.Onboarding
{
    /// <summary>
    /// bkz. REST-270 - ilk kurulum wizard'ının tek iş mantığı yeri.
    ///
    /// TASARIM: her adım verisini DOĞRUDAN hedefine yazar (Identity, TenantProfile, ayar,
    /// UserPin, OU); wizard'a özel bir "taslak" deposu yoktur. Böylece kullanıcı wizard'ı yarıda
    /// bıraksa bile girdiği veri geçerli kalır ve tamamlanma kontrolü her zaman GERÇEK veriye
    /// bakar - "adım tamamlandı" bayrağı ile gerçek durum ayrışamaz.
    ///
    /// <c>CurrentStep</c> yalnızca "nerede kalındı" bilgisidir ve ilerleme geri alınmaz:
    /// kullanıcı geri dönüp bir adımı düzelttiğinde wizard başa sarmaz.
    /// </summary>
    [Authorize]
    public class OnboardingAppService : AppService, IOnboardingAppService
    {
        private readonly OnboardingTokenManager _onboardingTokenManager;
        private readonly TenantProfileManager _tenantProfileManager;
        private readonly ITenantProfileAppService _tenantProfileAppService;
        private readonly UserPasswordManager _userPasswordManager;
        private readonly UserPinManager _userPinManager;
        private readonly CustomOrganizationUnitManager _organizationUnitManager;
        private readonly IOrganizationUnitRepository _organizationUnitRepository;
        private readonly IOnboardingTenantInfoProvider _tenantInfoProvider;
        private readonly ISettingManager _settingManager;
        private readonly ISettingDefinitionManager _settingDefinitionManager;
        private readonly IOptions<LegalTermsOptions> _legalTermsOptions;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public OnboardingAppService(
            OnboardingTokenManager onboardingTokenManager,
            TenantProfileManager tenantProfileManager,
            ITenantProfileAppService tenantProfileAppService,
            UserPasswordManager userPasswordManager,
            UserPinManager userPinManager,
            CustomOrganizationUnitManager organizationUnitManager,
            IOrganizationUnitRepository organizationUnitRepository,
            IOnboardingTenantInfoProvider tenantInfoProvider,
            ISettingManager settingManager,
            ISettingDefinitionManager settingDefinitionManager,
            IOptions<LegalTermsOptions> legalTermsOptions,
            IHttpContextAccessor httpContextAccessor)
        {
            _onboardingTokenManager = onboardingTokenManager;
            _tenantProfileManager = tenantProfileManager;
            _tenantProfileAppService = tenantProfileAppService;
            _userPasswordManager = userPasswordManager;
            _userPinManager = userPinManager;
            _organizationUnitManager = organizationUnitManager;
            _organizationUnitRepository = organizationUnitRepository;
            _tenantInfoProvider = tenantInfoProvider;
            _settingManager = settingManager;
            _settingDefinitionManager = settingDefinitionManager;
            _legalTermsOptions = legalTermsOptions;
            _httpContextAccessor = httpContextAccessor;
        }

        private string? CurrentIpAddress => _httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString();

        public async Task<OnboardingStateDto> GetStateAsync()
        {
            await EnsureTenantAsync();
            return await BuildStateAsync();
        }

        public async Task<OnboardingStateDto> SetPasswordAsync(SetOnboardingPasswordDto input)
        {
            await EnsureCanSubmitAsync(OnboardingStep.Password);

            // Parola politikası (uzunluk/karmaşıklık) UserPasswordManager içinde ABP'nin kendi
            // doğrulayıcısıyla uygulanır; burada tekrar edilmez.
            await _userPasswordManager.SetInitialPasswordAsync(
                CurrentUser.GetId(),
                input.NewPassword,
                CurrentIpAddress);

            return await AdvanceAsync(OnboardingStep.Password);
        }

        public async Task<OnboardingStateDto> SaveContactAsync(UpdateTenantProfileContactDto input)
        {
            await EnsureCanSubmitAsync(OnboardingStep.Contact);

            await _tenantProfileAppService.UpdateContactAsync(input);

            return await AdvanceAsync(OnboardingStep.Contact);
        }

        public async Task<OnboardingStateDto> SaveBusinessAsync(SaveOnboardingBusinessDto input)
        {
            await EnsureCanSubmitAsync(OnboardingStep.Business);

            await _tenantProfileAppService.UpdateBusinessAsync(new UpdateTenantProfileBusinessDto
            {
                BusinessType = input.BusinessType,
                ServiceTypes = input.ServiceTypes,
                SeatCapacity = input.SeatCapacity,
                BranchCount = input.BranchCount,
                EmployeeRange = input.EmployeeRange
            });

            // Bunlar uygulamanın DAVRANIŞINI değiştirdiği için ayara yazılır (REST-266 kuralı).
            // ABP'nin/uygulamanın KENDİ ayar adları kullanılıyor; paralel bir ayar tanımlamak
            // saatin ve dilin iki ayrı yerden okunmasına yol açardı.
            await TrySetSettingAsync(TimingSettingNames.TimeZone, input.TimeZone);
            await TrySetSettingAsync(DefaultLanguageSettingName, input.DefaultLanguage);

            return await AdvanceAsync(OnboardingStep.Business);
        }

        public async Task<OnboardingStateDto> AcceptTermsAsync(AcceptTermsDto input)
        {
            await EnsureCanSubmitAsync(OnboardingStep.Terms);

            await _tenantProfileAppService.AcceptTermsAsync(input);

            return await AdvanceAsync(OnboardingStep.Terms);
        }

        public async Task<OnboardingStateDto> SetPinAsync(SetInitialPinDto input)
        {
            await EnsureCanSubmitAsync(OnboardingStep.Pin);

            // İdempotenlik: kullanıcı geri dönüp PIN adımını tekrar gönderirse hata almamalı.
            // SetInitialPinAsync ikinci çağrıda AlreadySet hatası verdiği için burada ayrım yapılır.
            if (await _userPinManager.HasPinAsync(CurrentUser.GetId()))
            {
                await _userPinManager.ResetPinAsync(CurrentUser.GetId(), input.Pin);
            }
            else
            {
                await _userPinManager.SetInitialPinAsync(CurrentUser.GetId(), input.Pin);
            }

            return await AdvanceAsync(OnboardingStep.Pin);
        }

        public async Task<OnboardingStateDto> CreateFirstBranchAsync(CreateFirstBranchDto input)
        {
            await EnsureCanSubmitAsync(OnboardingStep.Branch);

            // İdempotenlik: adım ikinci kez gönderilirse ikinci bir şube açılmamalı.
            if (await _organizationUnitRepository.GetCountAsync() == 0)
            {
                var organizationUnit = await _organizationUnitManager.CreateAsync(input.DisplayName);
                await _organizationUnitRepository.InsertAsync(organizationUnit, autoSave: true);
            }

            return await AdvanceAsync(OnboardingStep.Branch);
        }

        public async Task<OnboardingStateDto> SkipBranchAsync()
        {
            await EnsureCanSubmitAsync(OnboardingStep.Branch);

            return await AdvanceAsync(OnboardingStep.Branch);
        }

        public async Task<OnboardingStateDto> CompleteAsync()
        {
            await EnsureTenantAsync();
            await EnsureNotCompletedAsync();

            var state = await BuildStateAsync();
            if (!state.CanComplete)
            {
                throw new BusinessException(SharedErrorCodes.OnboardingStepsIncomplete);
            }

            await _settingManager.SetForCurrentTenantAsync(
                OnboardingSettings.Status, nameof(OnboardingStatus.Completed));

            // Bekleyen davet artık kullanılamamalı: kurulum bittikten sonra hâlâ geçerli bir
            // giriş linki, parola bilmeden hesaba girmenin kalıcı yolu olurdu.
            await _onboardingTokenManager.RevokeAsync(CurrentTenant.Id!.Value);

            // onboarding_pending claim'i bir sonraki istekte kendiliğinden düşer
            // (OnboardingDynamicClaimsContributor her istekte yeniden hesaplar).
            return await BuildStateAsync();
        }

        /// <summary>ABP'nin varsayılan dil ayarı. Sabit, Volo.Abp.Localization'da public olarak açılmadığı için burada tanımlı.</summary>
        private const string DefaultLanguageSettingName = "Abp.Localization.DefaultLanguage";

        /// <summary>
        /// Ayar YALNIZCA tanımlıysa yazılır.
        ///
        /// Gerekçe ölçüldü: <c>Abp.Timing.Timezone</c> bu çözümde hiçbir modül tarafından
        /// TANIMLANMIYOR. Tanımsız bir ada yazmak, hiçbir şeyin okumadığı yetim bir satır
        /// üretir - yani kullanıcı zaman dilimini seçer, kaydedildiğini sanır ve uygulama onu
        /// hiç kullanmaz. Sessizce yanlış davranmaktansa yazmamak ve bunu görünür kılmak daha
        /// doğru. Ayar tanımı eklendiği anda burası kendiliğinden çalışmaya başlar.
        /// </summary>
        private async Task TrySetSettingAsync(string name, string? value)
        {
            if (value.IsNullOrWhiteSpace())
            {
                return;
            }

            if (await _settingDefinitionManager.GetOrNullAsync(name) == null)
            {
                Logger.LogWarning(
                    "Onboarding: {SettingName} ayarı tanımlı olmadığı için yazılmadı. Kullanıcının seçtiği değer kaybolur; ayar tanımı eklenmelidir.",
                    name);
                return;
            }

            await _settingManager.SetForCurrentTenantAsync(name, value!);
        }

        private async Task<OnboardingStateDto> AdvanceAsync(OnboardingStep completedStep)
        {
            var currentStep = await GetCurrentStepAsync();
            var nextStep = OnboardingStepPolicy.Advance(currentStep, completedStep);

            if (nextStep != currentStep)
            {
                await _settingManager.SetForCurrentTenantAsync(
                    OnboardingSettings.CurrentStep, nextStep.ToString());
            }

            return await BuildStateAsync();
        }

        private async Task<OnboardingStateDto> BuildStateAsync()
        {
            var profile = await _tenantProfileAppService.GetAsync();
            var currentVersion = _legalTermsOptions.Value.TermsVersion;
            var entity = await _tenantProfileManager.FindForCurrentTenantAsync();

            var isTermsAccepted = entity?.HasAcceptedTerms(currentVersion) ?? false;
            var isPinSet = await _userPinManager.HasPinAsync(CurrentUser.GetId());
            var currentStep = await GetCurrentStepAsync();
            var status = await GetStatusAsync();

            return new OnboardingStateDto
            {
                Status = status,
                CurrentStep = currentStep,
                TenantDisplayName = await _tenantInfoProvider.GetDisplayNameAsync() ?? CurrentTenant.Name,
                AdminEmail = CurrentUser.Email,
                Profile = profile,
                IsTermsAccepted = isTermsAccepted,
                IsPinSet = isPinSet,

                // "Bitirilebilir mi" kararı GERÇEK veriye bakar, adım sayacına değil - tek
                // istisna parola: kullanıcının parolası olduğu zaten kesin (davetle giriş yaptı),
                // wizard'da BELİRLEDİĞİNİ ancak ilerlemeden anlayabiliriz.
                CanComplete = status != OnboardingStatus.Completed
                              && currentStep > OnboardingStep.Password
                              && profile.IsContactComplete
                              && profile.IsBusinessComplete
                              && isTermsAccepted
                              && isPinSet
            };
        }

        private async Task<OnboardingStep> GetCurrentStepAsync()
        {
            return OnboardingStepPolicy.Parse(await SettingProvider.GetOrNullAsync(OnboardingSettings.CurrentStep));
        }

        private async Task<OnboardingStatus> GetStatusAsync()
        {
            var value = await SettingProvider.GetOrNullAsync(OnboardingSettings.Status);

            return Enum.TryParse<OnboardingStatus>(value, ignoreCase: true, out var parsed)
                ? parsed
                : OnboardingStatus.NotStarted;
        }

        private async Task EnsureCanSubmitAsync(OnboardingStep requestedStep)
        {
            await EnsureTenantAsync();
            await EnsureNotCompletedAsync();

            var currentStep = await GetCurrentStepAsync();
            if (!OnboardingStepPolicy.CanSubmit(currentStep, requestedStep))
            {
                throw new BusinessException(SharedErrorCodes.OnboardingStepOutOfOrder)
                    .WithData("CurrentStep", currentStep.ToString())
                    .WithData("RequestedStep", requestedStep.ToString());
            }
        }

        private Task EnsureTenantAsync()
        {
            if (CurrentTenant.Id == null)
            {
                throw new BusinessException(SharedErrorCodes.OnboardingTenantRequired);
            }

            // İKİNCİ SAVUNMA HATTI: OnboardingDynamicClaimsContributor claim'i yalnızca sahibe
            // ekliyor, dolayısıyla personel hesapları normalde bu uçlara hiç yönlendirilmiyor.
            // Ama arayüzü atlayıp API'ye doğrudan istek atan bir personel hesabına karşı bu
            // kontrol olmadan hiçbir şey durdurmazdı - kurulum sahibinin dışında biri tarafından
            // tamamlanabilir/değiştirilebilir hale gelirdi.
            if (!string.Equals(
                    CurrentUser.UserName,
                    IdentityDataSeedContributor.AdminUserNameDefaultValue,
                    StringComparison.OrdinalIgnoreCase))
            {
                throw new AbpAuthorizationException();
            }

            return Task.CompletedTask;
        }

        private async Task EnsureNotCompletedAsync()
        {
            if (await GetStatusAsync() == OnboardingStatus.Completed)
            {
                throw new BusinessException(SharedErrorCodes.OnboardingAlreadyCompleted);
            }
        }
    }
}
