using System;
using System.Collections.Generic;

namespace Restaurant.BranchBox
{
    /// <summary>
    /// Kutunun kim olduğunu söyleyen yapılandırma. Kutu TEK KİRACI, TEK ŞUBE çalışır: kiracı ve
    /// şube istekten çözülmez, provizyonda sabitlenir (bkz. ADR.md → ŞUBE KUTUSU). Bu yüzden
    /// kutuda tenant resolver zinciri yoktur — `?__tenant=` gibi bir yolla kimlik doğrulamayı ezip
    /// başka kiracıya geçme yüzeyi hiç oluşmaz.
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
        /// Kutu buluta ulaşamazken oturumların geçerli kaldığı süre; güvenlik ile süreklilik
        /// arasında bilinçli bir denge. Kısa süre, sıradan bir internet kesintisinde şubeyi durdurur.
        /// Sonsuz süre, çalınıp ağdan koparılmış bir kutunun iptal edilmiş kullanıcılarla satışa
        /// devam etmesine izin verir.
        /// <para>
        /// Varsayılan 7 gün: hat arızası çoğunlukla birkaç günde çözülür; bir hafta merkezle
        /// konuşmamış kutunun kullanıcı listesine güvenilmez. Katalog bayatlığı (varsayılan 24 saat)
        /// satışı durdurmaz; bu süre dolunca ise oturumlar düşer.
        /// </para>
        /// </summary>
        public TimeSpan OfflineSessionLifetime { get; set; } = TimeSpan.FromDays(7);

        /// <summary>
        /// Elle kurulmuş LAN sertifikası zinciri (`fullchain.pem`). Yönetilen sertifika döngüsü
        /// açıksa bu yol yedektir: kutu anahtarını kendisi üretir (<c>identity/lan-cert/</c>), buluta
        /// yalnız CSR gönderir ve bulutun ACME ile aldığı sertifikayı etkinleştirir; sağlayıcı önce
        /// onu sunar. Kutuda ACME istemcisi ve DNS API anahtarı bulunmaz.
        /// Sürüm dizinlerinin dışında durmalıdır (ör. `config/`), yoksa her güncellemede kaybolur.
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
        /// Bu liste ikinci savunma hattıdır. Birincisi: beş modülün (Shared, Product, Order,
        /// Inventory, Recipe) yönetim controller'ları ayrı projelerdedir ve kutunun sürecine hiç
        /// girmez. Liste, tek bir `[HttpPost]`'un yanlış projeye yazılıp yüzeyi sessizce açmasına
        /// karşı durur. Arıza yönü: yeni bir yönetim ucu kazara açılmaz, ama buraya eklenmeyen yeni
        /// bir satış ucu kutuda sessizce 404 döner.
        /// </summary>
        public List<string> AllowedApiPrefixes { get; set; } = new()
        {
            // Çerçeve
            "/api/abp/application-configuration",

            // Yerel giriş. Kutu kendi çerezini verir; bulut oturumu kullanılmaz.
            "/api/branchbox/account",

            // Kutu bağlantı ve senkron durumu
            "/api/branchbox/status",

            // Satış
            "/api/order/orders",

            // Vardiya ve kasa
            "/api/shared/business-days",
            "/api/shared/cash-sessions",
            "/api/shared/branch-operations",
            "/api/shared/organization-unit-contexts",

            // Oturum güvenliği (kesintide de geçerli)
            "/api/shared/session-lock"
        };

        /// <summary>
        /// Kutuya aktarılan geçmişin yerel ekranlarda okunduğu uç ekler. Bunlarda <c>GET</c> ve
        /// <c>HEAD</c> geçer; yazma yalnız <see cref="AllowedApiOperations"/>'ta listeliyse geçer,
        /// değilse 404 döner.
        /// <para>
        /// Ayrı liste olmasının sebebi: bu controller'lar okuma ve yazmayı aynı önekte topluyor (ör.
        /// <c>/api/inventory/stock-counts</c> hem listeliyor hem sayım açıyor). Önekleri
        /// <see cref="AllowedApiPrefixes"/>'a koymak bütün yazma fiillerini açardı.
        /// </para>
        /// </summary>
        public List<string> ReadOnlyApiPrefixes { get; set; } = new()
        {
            // Katalog: yalnız okuma. Ürün, menü, kampanya ve masa yönetimi uçları kutunun yüklediği
            // BranchBox dilimlerinde yoktur (ProductBranchBoxHttpApiModule, OrderBranchBoxHttpApiModule);
            // stok ve reçete dilimleri de yönetim uçlarını taşımaz. Buradaki fiil kısıtı bilinçli bir
            // üçüncü savunmadır: bu dilimlere kazara bir yönetim yazması eklenirse ara katman onu 404'e
            // düşürür.
            "/api/products",
            "/api/menus",
            "/api/campaigns",
            "/api/modifier-groups",
            "/api/order/tables",

            // PIN: kutuda yalnız DURUM sorgusu yayınlanır; mutasyon bulut otoritesindedir.
            "/api/shared/user-pin",

            // Şube güvenlik ayarları: hareketsizlik kilidinin süresi buradan okunur. Uç yayınlanmazsa
            // istemci zamanlayıcıyı kurmaz ve başıboş kalan terminal otomatik kilitlenmez; kilit ekranı
            // ve zorlama ara katmanı çalıştığı için belirti görünmez. Yazma bulut otoritesindedir
            // (BranchSecuritySettingsAdminController).
            "/api/shared/branch-security-settings",

            // Stok geçmişi ve belgeler
            "/api/inventory/stock-transactions",
            "/api/inventory/goods-receipts",
            "/api/inventory/purchase-orders",
            "/api/inventory/stock-counts",
            "/api/inventory/stock-transfers",
            "/api/inventory/supplier-returns",
            "/api/inventory/production-orders",
            "/api/inventory/ingredients",
            "/api/inventory/suppliers",

            // Reçeteler ve maliyet
            "/api/recipes",
            "/api/inventory/cost-reports",

            // Satış raporları. Gün sonu raporu (/api/shared/day-end-reports) kutuda yayınlanmaz:
            // controller (DayEndReportController) yalnız bulut dilimindedir, ekran da kutu menüsünde
            // gizlidir (navigation.ts → availableInBox). Öneki buraya eklemeyin: route map'lenmediği
            // için istek yine 404 döner, liste ise yüzeyi olduğundan geniş gösterir.
            "/api/order/reports"
        };

        /// <summary>
        /// Kutuda izin verilen operasyonel stok yazmaları. Önek bütünü açılmaz; yalnız burada
        /// tanımlı HTTP yöntemi ve route şablonu ikinci savunma hattından geçer.
        /// </summary>
        public List<BranchBoxApiOperation> AllowedApiOperations { get; set; } = new()
        {
            new("POST", "/api/inventory/goods-receipts"),
            new("POST", "/api/inventory/stock-counts"),
            new("POST", "/api/inventory/stock-counts/{id}/start"),
            new("PUT", "/api/inventory/stock-counts/{id}/lines/{ingredientId}"),
            new("POST", "/api/inventory/stock-counts/{id}/approve"),
            new("POST", "/api/inventory/stock-counts/{id}/cancel"),
            new("POST", "/api/inventory/production-orders/preview"),
            new("POST", "/api/inventory/production-orders"),
            new("POST", "/api/inventory/stock-transactions"),
            new("POST", "/api/inventory/supplier-returns"),
            new("POST", "/api/inventory/stock-transfers"),
            new("POST", "/api/inventory/stock-transfers/{id}/send"),
            new("POST", "/api/inventory/stock-transfers/{id}/receive"),
            new("POST", "/api/inventory/stock-transfers/{id}/cancel")
        };

        /// <summary>
        /// Kutu açılırken TenantId ve OrganizationUnitId boşsa patlar. 
        /// <para>
        /// Bu kutu tek kiracı ve tek
        /// şube çalıştığı için istekten çözülmez, provizyonda sabitlenir. Bu yüzden açılışta doğrulanır.
        /// </para>
        /// </summary>
        /// <exception cref="InvalidOperationException"></exception>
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

    public sealed record BranchBoxApiOperation(string Method, string RouteTemplate);
}
