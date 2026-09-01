using System;
using System.Threading.Tasks;
using Restaurant.Shared.Dtos;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Shared.Services
{
    /// <summary>
    /// Kiracı profilini okuma ve güncelleme servisleri. Kiracı profili, kiracının kendisi tarafından yönetilen ve kiracıya özel bilgileri içerir. Bu bilgiler, kiracının şirket bilgileri, iletişim bilgileri, fatura bilgileri, pazarlama izinleri ve sözleşme onayları gibi alanları kapsar.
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
        /// Mevcut kiracının sözleşme/KVKK onay durumu ve yürürlükteki sözleşme sürümü. Sözleşme onayı yoksa null döner.
        /// </summary>
        Task<LegalTermsDto> GetTermsAsync();

        /// <summary>
        /// Mevcut kiracının sözleşme/KVKK onayını kaydeder. Sözleşme onayı varsa günceller, yoksa oluşturur. Onaylanan sözleşme sürümü ve onay tarihi kaydedilir.
        /// </summary>
        Task<TenantProfileDto> AcceptTermsAsync(AcceptTermsDto input);

        /// <summary>
        /// Mevcut kiracının pazarlama izinlerini kaydeder. Pazarlama izni varsa günceller, yoksa oluşturur. Onaylanan pazarlama izni ve onay tarihi kaydedilir.
        /// </summary>
        Task<TenantProfileDto> UpdateMarketingConsentAsync(bool marketingConsent);

        /// <summary>Host tarafı: belirli bir kiracının profili. Profili yoksa boş profil döner.</summary>
        Task<TenantProfileDto> GetForTenantAsync(Guid tenantId);

        /// <summary>Host tarafı: tüm kiracıların profilleri, filtrelenebilir.</summary>
        Task<PagedResultDto<TenantProfileListItemDto>> GetListAsync(GetTenantProfileListInput input);
    }
}
