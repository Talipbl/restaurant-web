namespace Restaurant.Shared.Dtos
{
    /// <summary>
    /// bkz. REST-273 - onaylanacak metnin sürümü ve konumu.
    ///
    /// Metnin GÖVDESİ burada dönmüyor: hukuki metinler uzun ve statiktir, her istekte JSON
    /// içinde taşınması hem gereksiz hem de tarayıcı önbelleğinden yararlanmayı engeller.
    /// İstemci metni verilen adresten yükler, onayı ise <see cref="Version"/> ile gönderir.
    /// </summary>
    public class LegalTermsDto
    {
        /// <summary>Yürürlükteki sürüm. Onay bu değerle gönderilmelidir.</summary>
        public string Version { get; set; } = string.Empty;

        /// <summary>Metinlerin sunulduğu dil (istenen dil desteklenmiyorsa yedek dil).</summary>
        public string Culture { get; set; } = string.Empty;

        /// <summary>Kullanım şartları metninin adresi.</summary>
        public string TermsUrl { get; set; } = string.Empty;

        /// <summary>KVKK aydınlatma metninin adresi.</summary>
        public string PrivacyUrl { get; set; } = string.Empty;

        /// <summary>Kiracı bu sürümü zaten onayladı mı.</summary>
        public bool IsAccepted { get; set; }
    }
}
