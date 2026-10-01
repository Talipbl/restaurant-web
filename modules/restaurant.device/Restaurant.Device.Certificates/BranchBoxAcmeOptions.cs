using System;

namespace Restaurant.Devices.Certificates
{
    /// <summary>bkz. REST-331 Faz 4 - ACME otoritesi (<c>BranchBox:Certificates:Acme</c>).</summary>
    public class BranchBoxAcmeOptions
    {
        public const string SectionName = BranchBoxCertificateOptions.SectionName + ":Acme";

        public const string LetsEncryptProduction = "https://acme-v02.api.letsencrypt.org/directory";

        public const string LetsEncryptStaging = "https://acme-staging-v02.api.letsencrypt.org/directory";

        /// <summary>Dizin URL'i. Varsayılan STAGING: üretim otoritesi bilinçli bir yapılandırma kararıdır.</summary>
        public string DirectoryUrl { get; set; } = LetsEncryptStaging;

        /// <summary>Hesap iletişim adresi (sona erme uyarıları buraya gider).</summary>
        public string? ContactEmail { get; set; }

        /// <summary>
        /// ACME hesap anahtarı (ECDSA P-256, PEM). Sırdır; dosyada değil gizli yapılandırmada durur ki
        /// birden çok bulut örneği aynı hesabı kullansın. Boşsa otorite yapılandırılmamış sayılır.
        /// </summary>
        public string? AccountKeyPem { get; set; }

        /// <summary>TXT kaydı yazıldıktan sonra otoriteye "doğrula" demeden önceki bekleme.</summary>
        public TimeSpan PropagationDelay { get; set; } = TimeSpan.FromSeconds(20);

        /// <summary>Durum yoklama aralığı ve toplam süre sınırı.</summary>
        public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(3);

        public TimeSpan PollTimeout { get; set; } = TimeSpan.FromMinutes(5);

        public bool IsConfigured => !string.IsNullOrWhiteSpace(AccountKeyPem) && !string.IsNullOrWhiteSpace(DirectoryUrl);
    }

    /// <summary>bkz. REST-331 Faz 4 - Cloudflare DNS (<c>BranchBox:Certificates:Cloudflare</c>).</summary>
    public class BranchBoxCloudflareOptions
    {
        public const string SectionName = BranchBoxCertificateOptions.SectionName + ":Cloudflare";

        public string BaseUrl { get; set; } = "https://api.cloudflare.com/client/v4/";

        /// <summary>
        /// Yalnız kutu bölgesinde <c>Zone.DNS:Edit</c> yetkili API belirteci. Kiracı alan adlarının
        /// bölgesine yetkisi OLMAMALI: sızarsa zarar kutu adlarıyla sınırlı kalır.
        /// </summary>
        public string? ApiToken { get; set; }

        public string? ZoneId { get; set; }

        /// <summary>A kaydının TTL'i (saniye). Kutu IP'si değişince terminallerin yeni adrese geçme süresi.</summary>
        public int ARecordTtlSeconds { get; set; } = 300;

        public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiToken) && !string.IsNullOrWhiteSpace(ZoneId);
    }
}
