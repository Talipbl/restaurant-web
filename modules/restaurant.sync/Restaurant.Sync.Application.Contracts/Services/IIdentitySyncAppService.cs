using Restaurant.Sync.Dtos;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Restaurant.Sync.Services
{
    /// <summary>
    /// bkz. REST-297 - kutuya yerel giriş için gereken kimlik verisini veren servis.
    /// Katalogdan AYRI bir kanaldır; gerekçe <see cref="IIdentitySyncAppService.GetIdentityAsync"/>'de.
    /// </summary>
    public interface IIdentitySyncAppService : IApplicationService
    {
        /// <summary>
        /// Kutunun şubesinde giriş yapabilecek kullanıcıları, rolleri ve izinleri döner.
        ///
        /// <para>
        /// Katalog kanalıyla birleştirilmedi çünkü üç şey farklı: içerik sır taşır (PIN hash'i),
        /// kadans farklıdır (iptal haberinin gecikmesi doğrudan güvenlik sonucudur, kataloğun
        /// gecikmesi yalnız yanlış fiyattır) ve katalog sayfalaması sürerken kimlik turunun
        /// beklemesi iptali kataloğun sayfa sayısına bağımlı kılardı.
        /// </para>
        /// </summary>
        Task<IdentitySnapshotDto> GetIdentityAsync(IdentitySyncRequestDto input);
    }
}
