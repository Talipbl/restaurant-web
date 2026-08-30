using System;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Onboarding;
using Restaurant.Shared.Permissions;
using Restaurant.Shared.Services;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Shared.Onboarding
{
    /// <summary>
    /// bkz. REST-272 - işletme profilinin tek okuma/yazma yüzeyi.
    ///
    /// Sınıf düzeyinde [Authorize] YOK, izinler metot bazında: kiracı tarafı izinleri
    /// MultiTenancySides.Tenant, host tarafı izni MultiTenancySides.Host ile tanımlı olduğu için
    /// tek bir sınıf izni ikisinden birini daima bloklardı.
    ///
    /// Doğrulama burada DEĞİL, entity'nin setter'larında (bkz. TenantProfile): bu servis
    /// yalnızca yetkilendirme, kalıcılık ve DTO dönüşümünden sorumlu.
    /// </summary>
    public class TenantProfileAppService : AppService, ITenantProfileAppService
    {
        private readonly TenantProfileManager _tenantProfileManager;
        private readonly IRepository<TenantProfile, Guid> _repository;
        private readonly IDataFilter _dataFilter;
        private readonly IOptions<LegalTermsOptions> _legalTermsOptions;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public TenantProfileAppService(
            TenantProfileManager tenantProfileManager,
            IRepository<TenantProfile, Guid> repository,
            IDataFilter dataFilter,
            IOptions<LegalTermsOptions> legalTermsOptions,
            IHttpContextAccessor httpContextAccessor)
        {
            _tenantProfileManager = tenantProfileManager;
            _repository = repository;
            _dataFilter = dataFilter;
            _legalTermsOptions = legalTermsOptions;
            _httpContextAccessor = httpContextAccessor;
        }

        /// <summary>
        /// SessionLockAppService.CurrentIpAddress İLE AYNI kaynak. ForwardedHeaders middleware'i
        /// proxy arkasında bu değeri gerçek istemcinin IP'siyle değiştirir - o yüzden burada
        /// X-Forwarded-For başlığı elle OKUNMAZ (elle okumak, yapılandırılmamış bir ortamda
        /// sahte başlığa güvenmek olurdu).
        /// </summary>
        private string? CurrentIpAddress => _httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString();

        /// <summary>İstenen dil için metin yoksa yedek dile düşülür - onay ekranı boş kalmamalı.</summary>
        private static string ResolveCulture(LegalTermsOptions options)
        {
            var culture = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;

            return LegalTermsOptions.SupportedCultures.Contains(culture)
                ? culture
                : options.FallbackCulture;
        }

        [Authorize(Policy = SharedPermissions.TenantProfiles.Default)]
        public async Task<TenantProfileDto> GetAsync()
        {
            var profile = await _tenantProfileManager.FindForCurrentTenantAsync();

            // Okuma yan etki üretmemeli: kayıt yoksa oluşturmuyoruz, boş bir profil dönüyoruz.
            // Kayıt ilk YAZIMDA açılır (bkz. TenantProfileManager.GetOrCreateAsync).
            return profile == null
                ? new TenantProfileDto { TenantId = CurrentTenant.Id }
                : MapToDto(profile);
        }

        [Authorize(Policy = SharedPermissions.TenantProfiles.Manage)]
        public async Task<TenantProfileDto> UpdateContactAsync(UpdateTenantProfileContactDto input)
        {
            var profile = await _tenantProfileManager.GetOrCreateAsync();

            profile.SetContact(input.FullName, input.Title, input.Email, input.Phone);

            return await SaveAsync(profile);
        }

        [Authorize(Policy = SharedPermissions.TenantProfiles.Manage)]
        public async Task<TenantProfileDto> UpdateCompanyAsync(UpdateTenantProfileCompanyDto input)
        {
            var profile = await _tenantProfileManager.GetOrCreateAsync();

            profile.SetCompany(
                input.LegalName,
                input.LegalEntityType,
                input.TaxOffice,
                input.TaxNumber,
                input.MersisNo);

            // Adres bu bölümün parçası ama gönderilmediyse mevcut adrese DOKUNULMAZ - bölüm
            // bazlı güncellemenin diğer verileri sıfırlamaması kuralı burada da geçerli.
            if (input.BusinessAddress != null)
            {
                profile.SetBusinessAddress(MapToAddress(input.BusinessAddress));
            }

            return await SaveAsync(profile);
        }

        [Authorize(Policy = SharedPermissions.TenantProfiles.Manage)]
        public async Task<TenantProfileDto> UpdateBusinessAsync(UpdateTenantProfileBusinessDto input)
        {
            var profile = await _tenantProfileManager.GetOrCreateAsync();

            profile.SetBusiness(
                input.BusinessType,
                input.ServiceTypes,
                input.SeatCapacity,
                input.BranchCount,
                input.EmployeeRange);

            return await SaveAsync(profile);
        }

        [Authorize(Policy = SharedPermissions.TenantProfiles.Manage)]
        public async Task<TenantProfileDto> UpdateBillingAsync(UpdateTenantProfileBillingDto input)
        {
            var profile = await _tenantProfileManager.GetOrCreateAsync();

            profile.SetBilling(
                input.BillingEmail,
                input.BillingAddress == null ? null : MapToAddress(input.BillingAddress),
                input.IsEInvoiceTaxpayer);

            return await SaveAsync(profile);
        }

        [Authorize(Policy = SharedPermissions.TenantProfiles.Manage)]
        public async Task<TenantProfileDto> UpdateChannelsAsync(UpdateTenantProfileChannelsDto input)
        {
            var profile = await _tenantProfileManager.GetOrCreateAsync();

            profile.SetChannels(input.Website, input.InstagramHandle);

            return await SaveAsync(profile);
        }

        [Authorize(Policy = SharedPermissions.TenantProfiles.Default)]
        public async Task<LegalTermsDto> GetTermsAsync()
        {
            var options = _legalTermsOptions.Value;
            var culture = ResolveCulture(options);
            var profile = await _tenantProfileManager.FindForCurrentTenantAsync();

            return new LegalTermsDto
            {
                Version = options.TermsVersion,
                Culture = culture,
                TermsUrl = $"{options.BaseUrl}/{options.TermsVersion}/terms.{culture}.html",
                PrivacyUrl = $"{options.BaseUrl}/{options.TermsVersion}/privacy.{culture}.html",
                IsAccepted = profile?.HasAcceptedTerms(options.TermsVersion) ?? false
            };
        }

        [Authorize(Policy = SharedPermissions.TenantProfiles.Manage)]
        public async Task<TenantProfileDto> AcceptTermsAsync(AcceptTermsDto input)
        {
            var currentVersion = _legalTermsOptions.Value.TermsVersion;

            // Kullanıcı eski bir sayfayı açık bırakmış olabilir; görmediği bir metni onaylamış
            // saymak, onayın hukuki değerini tamamen ortadan kaldırır.
            if (!string.Equals(input.Version?.Trim(), currentVersion, StringComparison.Ordinal))
            {
                throw new BusinessException(SharedErrorCodes.TenantProfileTermsVersionMismatch)
                    .WithData("CurrentVersion", currentVersion);
            }

            var profile = await _tenantProfileManager.GetOrCreateAsync();

            profile.AcceptTerms(
                currentVersion,
                Clock.Now,
                CurrentIpAddress,
                CurrentUser.Id,
                input.MarketingConsent);

            return await SaveAsync(profile);
        }

        [Authorize(Policy = SharedPermissions.TenantProfiles.Manage)]
        public async Task<TenantProfileDto> UpdateMarketingConsentAsync(bool marketingConsent)
        {
            var profile = await _tenantProfileManager.GetOrCreateAsync();

            profile.SetMarketingConsent(marketingConsent);

            return await SaveAsync(profile);
        }

        [Authorize(Policy = SharedPermissions.TenantProfiles.ViewAll)]
        public async Task<TenantProfileDto> GetForTenantAsync(Guid tenantId)
        {
            var profile = await _tenantProfileManager.FindForTenantAsync(tenantId);

            return profile == null
                ? new TenantProfileDto { TenantId = tenantId }
                : MapToDto(profile);
        }

        [Authorize(Policy = SharedPermissions.TenantProfiles.ViewAll)]
        public async Task<PagedResultDto<TenantProfileListItemDto>> GetListAsync(GetTenantProfileListInput input)
        {
            // Host bağlamında IMultiTenant filtresi TÜM kiracı satırlarını gizler; kiracılar
            // ARASI bir liste ancak filtre kapatılarak alınabilir. Kapsam bu bloğun dışına
            // taşmıyor ve uç nokta host-only bir izinle korunuyor.
            using (_dataFilter.Disable<IMultiTenant>())
            {
                var queryable = await _repository.GetQueryableAsync();

                queryable = ApplyFilters(queryable, input);

                var totalCount = await AsyncExecuter.CountAsync(queryable);

                var items = await AsyncExecuter.ToListAsync(
                    queryable
                        .OrderBy(x => x.LegalName ?? x.ContactFullName)
                        .Skip(input.SkipCount)
                        .Take(input.MaxResultCount));

                return new PagedResultDto<TenantProfileListItemDto>(
                    totalCount,
                    items.Select(MapToListItemDto).ToList());
            }
        }

        private static IQueryable<TenantProfile> ApplyFilters(
            IQueryable<TenantProfile> queryable,
            GetTenantProfileListInput input)
        {
            if (input.OnlyIncomplete)
            {
                // "Eksik" = "tam değil". Tamlık kuralı veritabanında çalıştırılabilir bir ifade
                // olarak TenantProfileCompleteness'ta duruyor; profilleri belleğe çekip
                // CompletionPercentage'a bakmıyoruz.
                var incomplete = Expression.Lambda<Func<TenantProfile, bool>>(
                    Expression.Not(TenantProfileCompleteness.Complete.Body),
                    TenantProfileCompleteness.Complete.Parameters);

                queryable = queryable.Where(incomplete);
            }

            if (input.BusinessType.HasValue)
            {
                queryable = queryable.Where(x => x.BusinessType == input.BusinessType.Value);
            }

            if (!input.City.IsNullOrWhiteSpace())
            {
                queryable = queryable.Where(x => x.BusinessAddress.City.Contains(input.City!));
            }

            if (!input.Filter.IsNullOrWhiteSpace())
            {
                queryable = queryable.Where(x =>
                    (x.ContactFullName != null && x.ContactFullName.Contains(input.Filter!)) ||
                    (x.LegalName != null && x.LegalName.Contains(input.Filter!)) ||
                    (x.ContactEmail != null && x.ContactEmail.Contains(input.Filter!)));
            }

            return queryable;
        }

        private async Task<TenantProfileDto> SaveAsync(TenantProfile profile)
        {
            await _repository.UpdateAsync(profile, autoSave: true);
            return MapToDto(profile);
        }

        private static Address MapToAddress(AddressDto dto)
        {
            return new Address(dto.Country, dto.City, dto.District, dto.Line, dto.PostalCode);
        }

        private static AddressDto MapToAddressDto(Address address)
        {
            return new AddressDto
            {
                Country = address.Country,
                City = address.City,
                District = address.District,
                Line = address.Line,
                PostalCode = address.PostalCode
            };
        }

        private static TenantProfileDto MapToDto(TenantProfile profile) => new()
        {
            Id = profile.Id,
            TenantId = profile.TenantId,
            ContactFullName = profile.ContactFullName,
            ContactTitle = profile.ContactTitle,
            ContactEmail = profile.ContactEmail,
            ContactPhone = profile.ContactPhone,
            ContactEmailVerifiedAt = profile.ContactEmailVerifiedAt,
            LegalName = profile.LegalName,
            LegalEntityType = profile.LegalEntityType,
            TaxOffice = profile.TaxOffice,
            TaxNumber = profile.TaxNumber,
            MersisNo = profile.MersisNo,
            BusinessAddress = MapToAddressDto(profile.BusinessAddress),
            BillingAddress = MapToAddressDto(profile.BillingAddress),
            BusinessType = profile.BusinessType,
            ServiceTypes = profile.ServiceTypes,
            SeatCapacity = profile.SeatCapacity,
            BranchCount = profile.BranchCount,
            EmployeeRange = profile.EmployeeRange,
            BillingEmail = profile.BillingEmail,
            IsEInvoiceTaxpayer = profile.IsEInvoiceTaxpayer,
            Website = profile.Website,
            InstagramHandle = profile.InstagramHandle,
            TermsVersion = profile.TermsVersion,
            TermsAcceptedAt = profile.TermsAcceptedAt,
            TermsAcceptedByUserId = profile.TermsAcceptedByUserId,
            MarketingConsent = profile.MarketingConsent,
            CompletionPercentage = profile.CompletionPercentage,
            IsContactComplete = profile.IsContactComplete,
            IsCompanyComplete = profile.IsCompanyComplete,
            IsBusinessComplete = profile.IsBusinessComplete,
            IsBillingComplete = profile.IsBillingComplete
        };

        private static TenantProfileListItemDto MapToListItemDto(TenantProfile profile) => new()
        {
            Id = profile.Id,
            TenantId = profile.TenantId,
            ContactFullName = profile.ContactFullName,
            ContactPhone = profile.ContactPhone,
            ContactEmail = profile.ContactEmail,
            LegalName = profile.LegalName,
            BusinessType = profile.BusinessType,
            City = profile.BusinessAddress.City,
            CompletionPercentage = profile.CompletionPercentage
        };
    }
}
