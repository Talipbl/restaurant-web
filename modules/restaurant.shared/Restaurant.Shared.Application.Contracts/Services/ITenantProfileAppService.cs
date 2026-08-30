using System;
using System.Threading.Tasks;
using Restaurant.Shared.Dtos;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Shared.Services
{
    /// <summary>
    /// bkz. REST-272 - işletme profilinin TEK okuma/yazma yüzeyi.
    ///
    /// Üç tüketici de (onboarding wizard'ı, Ayarlar › İşletme Profili ekranı, host admin kiracı
    /// detayı) buradan geçer; doğrulama mantığının ikinci bir kopyası yazılmamalıdır.
    ///
    /// Update metotları BÖLÜM bazlıdır: wizard adım adım kaydeder, profil ekranı bölüm bölüm
    /// düzenler - ikisi de aynı API ile karşılanır ve bir bölümü kaydetmek diğerlerini sıfırlamaz.
    /// </summary>
    public interface ITenantProfileAppService : IApplicationService
    {
        /// <summary>
        /// Mevcut kiracının profili. Kayıt henüz yoksa BOŞ bir profil döner - kayıt ilk yazımda
        /// oluşturulur, okuma yan etki üretmez.
        /// </summary>
        Task<TenantProfileDto> GetAsync();

        Task<TenantProfileDto> UpdateContactAsync(UpdateTenantProfileContactDto input);

        Task<TenantProfileDto> UpdateCompanyAsync(UpdateTenantProfileCompanyDto input);

        Task<TenantProfileDto> UpdateBusinessAsync(UpdateTenantProfileBusinessDto input);

        Task<TenantProfileDto> UpdateBillingAsync(UpdateTenantProfileBillingDto input);

        Task<TenantProfileDto> UpdateChannelsAsync(UpdateTenantProfileChannelsDto input);

        /// <summary>
        /// bkz. REST-273 - yürürlükteki sözleşme sürümü, metin adresleri ve bu sürümün kiracı
        /// tarafından onaylanıp onaylanmadığı.
        /// </summary>
        Task<LegalTermsDto> GetTermsAsync();

        /// <summary>
        /// bkz. REST-273 - sözleşme/KVKK onayını kaydeder. Gönderilen sürüm yürürlükteki
        /// sürümle uyuşmuyorsa reddedilir.
        /// </summary>
        Task<TenantProfileDto> AcceptTermsAsync(AcceptTermsDto input);

        /// <summary>
        /// Pazarlama iletişimi izninin sonradan değiştirilmesi (KVKK: izin geri çekilebilir
        /// olmalıdır). Sözleşme onayını ETKİLEMEZ.
        /// </summary>
        Task<TenantProfileDto> UpdateMarketingConsentAsync(bool marketingConsent);

        /// <summary>Host tarafı: belirli bir kiracının profili. Profili yoksa boş profil döner.</summary>
        Task<TenantProfileDto> GetForTenantAsync(Guid tenantId);

        /// <summary>Host tarafı: tüm kiracıların profilleri, filtrelenebilir.</summary>
        Task<PagedResultDto<TenantProfileListItemDto>> GetListAsync(GetTenantProfileListInput input);
    }
}
