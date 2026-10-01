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
        /// bkz. REST-307 - ELLE kurulmuş LAN sertifikası zinciri (`fullchain.pem`).
        ///
        /// <para>
        /// bkz. REST-331 Faz 4 - yönetilen sertifika döngüsü açıksa bu yol YEDEKTİR: kutu anahtarını
        /// kendisi üretir (<c>identity/lan-cert/</c>), buluta yalnız CSR gönderir ve bulutun ACME ile
        /// aldığı sertifikayı etkinleştirir; sağlayıcı önce onu sunar. Kutuda ACME istemcisi ve DNS
        /// API anahtarı yine bulunmaz.
        /// </para>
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
        /// Bu liste artık BİRİNCİ savunma hattı değil, ikincisidir. REST-325 ile BEŞ modülün de
        /// (Shared, Product, Order, Inventory, Recipe) yönetim controller'ları ayrı projelere
        /// alındı; kutunun sürecine hiç girmiyorlar. Liste yine de duruyor, çünkü tek bir
        /// `[HttpPost]`'un yanlış projeye yazılması yüzeyi sessizce açar — ara katman o hatayı
        /// 404'e düşürür.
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

            // Vardiya ve kasa
            "/api/shared/business-days",
            "/api/shared/cash-sessions",
            "/api/shared/branch-operations",
            "/api/shared/organization-unit-contexts",

            // Oturum güvenliği (kesintide de geçerli)
            "/api/shared/session-lock"
        };

        /// <summary>
        /// bkz. REST-319 - kutuya AKTARILAN geçmişin yerel ekranlarda okunabildiği uç ekler.
        /// Bunlar için yalnız <c>GET</c> (ve <c>HEAD</c>) geçer; aynı controller'ların yazma
        /// fiilleri 404 döner.
        ///
        /// <para>
        /// Ayrı bir liste olmasının sebebi somut: bu controller'lar okuma ve yazmayı aynı yol
        /// önekinde topluyor (ör. <c>/api/inventory/stock-counts</c> hem listeliyor hem sayım
        /// açıyor). Önekleri <see cref="AllowedApiPrefixes"/>'a koymak, şubenin kutuda YENİ
        /// belge üretmesine izin vermek olurdu — kapsam kararı ise "satış + salt okunur geçmiş"
        /// (bkz. ADR.md). Fiil ayrımı yapılmasaydı, kutuda üretilen bir mal kabulü bulut hiç
        /// görmeyecekti.
        /// </para>
        /// </summary>
        public List<string> ReadOnlyApiPrefixes { get; set; } = new()
        {
            // bkz. REST-325 - katalog. Bunlar ARTIK yalnız okumadır: yönetim controller'ları
            // Product/Order modüllerinin BranchBox dilimine ayrıldığı için kutunun sürecine hiç
            // girmiyor (bkz. ProductBranchBoxHttpApiModule, OrderBranchBoxHttpApiModule).
            // Buradaki fiil kısıtı üçüncü kez aynı şeyi söylüyor ve bilinçli: ileride bu
            // projelere kazara bir yazma ucu eklenirse ara katman onu yine de 404'e düşürür.
            // Aynısı stok ve reçete için de geçerli (InventoryBranchBoxHttpApiModule,
            // RecipeBranchBoxHttpApiModule).
            "/api/products",
            "/api/menus",
            "/api/campaigns",
            "/api/modifier-groups",
            "/api/order/tables",

            // PIN: kutuda yalnız DURUM sorgusu yayınlanır; mutasyon bulut otoritesindedir.
            "/api/shared/user-pin",

            // Şube güvenlik ayarları: hareketsizlik kilidinin süresi buradan okunuyor. Uç
            // yayınlanmadığında istemci zamanlayıcıyı hiç kurmuyor ve terminal başıboş kalınca
            // OTOMATİK KİLİTLENMİYORDU - kilit ekranı ve zorlama ara katmanı çalıştığı için
            // belirti sessizdi. Yazma bulut otoritesindedir (BranchSecuritySettingsAdminController).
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

            // Satış raporları
            //
            // bkz. REST-331 - "/api/shared/day-end-reports" buradan ÇIKARILDI. Önek beyaz
            // listedeydi ama controller (DayEndReportController) yalnız bulut dilimindedir;
            // kutuda route hiç map'lenmediği için istek zaten 404 dönüyordu. Beyaz listenin
            // söylediği ile route tablosunun söylediği ayrışmış durumdaydı ve bu ayrışma,
            // yüzeyin gerçekte ne olduğunu okunamaz hâle getiriyordu. Gün sonu raporu kutuda
            // YAYINLANMAZ; ekran da kutu menüsünde gizlidir (bkz. navigation.ts → availableInBox).
            "/api/order/reports"
        };

        /// <summary>
        /// REST-329 operasyonel stok yazmaları. Önek bütünü açılmaz; yalnız burada tanımlı
        /// HTTP yöntemi ve route şablonu ikinci savunma hattından geçer.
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
