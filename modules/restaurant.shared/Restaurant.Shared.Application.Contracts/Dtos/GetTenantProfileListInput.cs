using Restaurant.Shared.Enums;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Shared.Dtos
{
    /// <summary>bkz. REST-272 - host admin profil listesi filtreleri.</summary>
    public class GetTenantProfileListInput : PagedAndSortedResultRequestDto
    {
        /// <summary>Yalnızca profili eksik (tamamlanma &lt; %100) kiracılar.</summary>
        public bool OnlyIncomplete { get; set; }

        public BusinessType? BusinessType { get; set; }

        /// <summary>İşletme adresinin ili. Tam eşleşme değil, "içerir" araması yapılır.</summary>
        public string? City { get; set; }

        /// <summary>Yetkili kişi adı, ticari ünvan veya e-posta içinde arar.</summary>
        public string? Filter { get; set; }
    }
}
