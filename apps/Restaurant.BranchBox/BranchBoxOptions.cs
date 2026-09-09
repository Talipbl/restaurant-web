using System;
using System.Collections.Generic;

namespace Restaurant.BranchBox
{
    /// <summary>
    /// Kutunun kim olduğunu söyleyen yapılandırma. Kutu TEK KİRACI, TEK ŞUBE çalışır: kiracı ve
    /// şube istekten çözülmez, provizyonda sabitlenir (bkz. ADR.md → ŞUBE KUTUSU). Bu yüzden
    /// kutuda tenant resolver zinciri yoktur — `?__tenant=` gibi bir yolla kimlik doğrulamayı ezip
    /// başka kiracıya geçme yüzeyi hiç oluşmaz (REST-245'in kutudaki karşılığı).
    /// </summary>
    public class BranchBoxOptions
    {
        public const string SectionName = "BranchBox";

        /// <summary>Kutunun hizmet verdiği kiracı. Boş bırakılamaz — doğrulama açılışta patlar.</summary>
        public Guid TenantId { get; set; }

        /// <summary>Kutunun hizmet verdiği şube (OrganizationUnit). Boş bırakılamaz.</summary>
        public Guid OrganizationUnitId { get; set; }

        /// <summary>Bu kutunun bulut tarafındaki kimliği; heartbeat ve senkron bunu kullanır (REST-281).</summary>
        public string? BoxId { get; set; }

        /// <summary>
        /// bkz. REST-297 - kutu buluta ulaşamazken oturumların ne kadar süre geçerli kalacağı.
        ///
        /// <para>
        /// Bu bir GÜVENLİK/SÜREKLİLİK dengesi ve bilinçli olarak yapılandırılabilir. Süre kısa
        /// olursa normal bir internet kesintisi şubeyi durdurur — çevrimdışı çalışmayı mümkün
        /// kılmak için verilen bütün emek geri alınır. Süre sonsuz olursa çalınıp ağdan koparılmış
        /// bir kutu, iptal edilmiş kullanıcılarla süresiz satış yapmaya devam eder.
        /// </para>
        ///
        /// <para>
        /// Varsayılan 7 gün: tipik bir hat arızası birkaç günde çözülür, ama bir hafta boyunca
        /// merkezle hiç konuşmamış bir kutunun kullanıcı listesine güvenilmez. Katalog bayatlığı
        /// (varsayılan 24 saat) bundan ayrıdır ve satışı DURDURMAZ; bu süre dolduğunda ise
        /// oturumlar düşer.
        /// </para>
        /// </summary>
        public TimeSpan OfflineSessionLifetime { get; set; } = TimeSpan.FromDays(7);

        /// <summary>
        /// bkz. REST-307 - LAN sertifikası zinciri (Let's Encrypt `fullchain.pem`). Sertifika
        /// kutuda ÜRETİLMEZ: bulut yeniler ve senkron kanalından dosya olarak iner, böylece
        /// kutuda ACME istemcisi ve DNS API anahtarı bulunmaz.
        ///
        /// Sürüm dizinlerinin DIŞINDA durmalıdır (ör. `config/`), yoksa her güncellemede kaybolur.
        /// </summary>
        public string? CertificatePath { get; set; }

        /// <summary>LAN sertifikasının özel anahtarı (`privkey.pem`).</summary>
        public string? CertificateKeyPath { get; set; }

        /// <summary>
        /// Sertifikanın bitmesine bu kadar gün kalınca health "uyarı"ya döner. Varsayılan 14 gün:
        /// Let's Encrypt 90 günlük sertifika verir ve 30 gün kala yenilemeye başlar; 14 gün,
        /// yenilemenin birkaç kez üst üste başarısız olduğunu gösterecek kadar geç, müdahale
        /// için yeterince erkendir.
        /// </summary>
        public int CertificateExpiryWarningDays { get; set; } = 14;

        /// <summary>Sertifika yolu verilmiş mi; verilmemişse kutu TLS veremez.</summary>
        public bool HasCertificateConfiguration =>
            !string.IsNullOrWhiteSpace(CertificatePath) && !string.IsNullOrWhiteSpace(CertificateKeyPath);

        /// <summary>
        /// Kutunun LAN'a açtığı API ön ekleri. Beyaz listedir: burada olmayan `/api/...` yolu 404
        /// döner (bkz. ApiAllowListMiddleware).
        ///
        /// Bu liste artık BİRİNCİ savunma hattı değil, ikincisidir. Shared modülünün yönetim
        /// controller'ları ayrı bir projeye alındığı için (bkz. SharedBranchBoxHttpApiModule) kutunun
        /// sürecine hiç girmiyorlar. Ama Product/Order/Inventory/Recipe modülleri hâlâ bütün olarak
        /// referanslanıyor ve bir modülü referanslamak onun TÜM controller'larını map'ler; liste bu
        /// yüzden duruyor.
        ///
        /// Arıza yönü şudur: liste default-deny olduğu için yeni bir YÖNETİM uç noktası kazara
        /// açılmaz — tersine, yeni bir SATIŞ uç noktası buraya eklenmezse kutuda sessizce 404 döner.
        /// </summary>
        public List<string> AllowedApiPrefixes { get; set; } = new()
        {
            // Çerçeve
            "/api/abp/application-configuration",

            // Yerel giriş (bkz. REST-297). Kutu kendi çerezini verir; bulut oturumu kullanılmaz.
            "/api/branchbox/account",

            // Kutu bağlantı ve senkron durumu (bkz. FED-180 & REST-312)
            "/api/branchbox/status",

            // Satış
            "/api/order/orders",
            "/api/order/tables",
            "/api/products",
            "/api/menus",
            "/api/campaigns",
            "/api/modifier-groups",

            // Vardiya ve kasa
            "/api/shared/business-days",
            "/api/shared/cash-sessions",
            "/api/shared/branch-operations",
            "/api/shared/organization-unit-contexts",

            // Oturum güvenliği (kesintide de geçerli)
            "/api/shared/session-lock",
            "/api/shared/user-pin"
        };

        public void Validate()
        {
            if (TenantId == Guid.Empty)
            {
                throw new InvalidOperationException(
                    $"{SectionName}:{nameof(TenantId)} yapılandırılmadan kutu başlatılamaz. " +
                    "Kutu tek kiracı çalışır ve kiracıyı istekten çözmez.");
            }

            if (OrganizationUnitId == Guid.Empty)
            {
                throw new InvalidOperationException(
                    $"{SectionName}:{nameof(OrganizationUnitId)} yapılandırılmadan kutu başlatılamaz. " +
                    "Kutu tek şube çalışır ve şubeyi istekten çözmez.");
            }
        }
    }
}
