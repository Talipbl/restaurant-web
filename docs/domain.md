# Domain

> İş, insan ve ajan arasındaki ortak dil. Burada olmayan bir terime ajan kendi anlamını uydurur.
> Şube kutusu sözlüğünün tamamı ve anlatısı **[KUTU-REHBERI.md](../KUTU-REHBERI.md) §1–§2**'dedir;
> aşağıdaki tablo oradaki terimleri kopyalamaz, yalnız en çok karıştırılanları sabitler.

## Ubiquitous language

| Term | Meaning | Notes / not to be confused with |
|---|---|---|
| Kiracı (tenant) | Sistemi kullanan işletme | Host ile karıştırma: host platformu işleten taraftır |
| Şube (OU) | Kiracının bir şubesi; kodda `OrganizationUnit` | Kiracı izolasyonunun altındaki ikinci izolasyon katmanı |
| Host | Platformu işleten taraf; kiracıların üstündeki yönetim seviyesi | Kodda "host" ayrıca çalıştırılabilir proje anlamına da gelir (bulut host'u, kutu host'u) |
| Bulut | Merkezdeki `Restaurant.Web` uygulaması | — |
| Kutu (BranchBox) | Şubedeki mini PC ve üzerindeki `Restaurant.BranchBox` uygulaması | Eski adı "SiteController" terk edildi |
| Terminal | Şubedeki kasa veya garson cihazı; tarayıcıdan kutuya bağlanır | Donanım cihazı (yazıcı, çekmece, ödeme) değildir |
| İş günü (`BusinessDay`) | Şubenin açıp kapattığı satış günü | Ayrı bir vardiya (Shift) aggregate'i yoktur; sınır iş günüdür |
| Kasa oturumu (`CashSession`) | Bir kasanın açılıştan kapanışa kadarki oturumu | Açık kasa varken kutu güncellemesi uygulanmaz |
| Yazma otoritesi / tek yazar | Bir şubenin operasyonel verisini yazmaya yetkili tek taraf (bulut ya da o şubenin kutusu) | `WriteAuthorityKind`; host'a değil otoriteye bağlıdır |
| Cutover (geçiş) | Şubenin yazma otoritesinin buluttan kutuya devri | Enrollment (kutunun kimlik alması) ile aynı şey değildir |
| Olay / yansıtma | Kutuda değişen kaydın son hâli / bulutun onu iş kuralı çalıştırmadan aynen yazması | Komut yolu (replay: bulutun kutudan gelen komutu yeniden çalıştırması) spec 0014'te silindi |
| Ayna (snapshot) / delta | Tam kopya / yalnız değişenler | Yapılandırma ve tanım kanalları ayna, katalog ve kimlik change-feed'dir |
| Revoke | Kutu kimliğinin bulutta bilinçli iptali | Çevrimdışı olmak revoke değildir |

## Business rules

Gerekçeleri ADR.md'dedir; her biri test edilebilir bir ifadedir.

- **BR-1:** Bir kullanıcı yalnız kendi kiracısının ve erişebildiği şubelerin verisini görür ve değiştirir.
- **BR-2:** Aktif kutusu olan şubeye bulut portalından (kutudan gelen olayın yansıtılması dışında) operasyonel yazma yapılamaz.
- **BR-3:** Kutuda aktarılmış geçmiş salt okunurdur; katalog, fiyat, reçete ve kullanıcı yönetimi kutuda yapılamaz.
- **BR-4:** `Payment` kaydı yalnız kesin cihaz onayından sonra oluşur; ödemede `Unknown` sonuç otomatik tekrar edilmez.
- **BR-5:** Revoke edilen kutu açık iş gününü, siparişleri ve kasa oturumlarını tamamlayabilir; yeni iş günü açamaz.
- **BR-6:** Açık kasa oturumu varken kutu güncellemesi başlatılmaz.
- **BR-7:** Açık siparişin stok sonucu, satır eklendikten sonraki reçete değişiminden etkilenmez.
- **BR-8:** Parola hash'i kutuya replike edilmez; kesintide giriş PIN ile kutuda doğrulanır.
- **BR-9:** Offline açılan iş gününün `BusinessDate` değeri bulutta yansıtılırken yeniden hesaplanmaz.
- **BR-10:** Davranış değiştiren yeni zorlama varsayılan kapalı gelir; önce backfill çalışır, sonra bayrak açılır.
- **BR-11:** Ürün kiracı genelinde bir katalog kaydıdır ve kimliğiyle her şube bağlamından erişilir; ürün
  **listesi** ise geçerli şube varken yalnız o şubede satışa açık ürünleri döndürür (karar: 2026-10-01).

## Key domain invariants

- **Kiracıya sızıntı = P0.** Kiracı veya şube sınırını delen her bulgu özellik işinden önce düzeltilir.
- **Bulut ile kutu aynı kuralla hesap yapar.** İkinci bir "hafif POS motoru" yazılmaz; fark para farkı olarak çıkar.
- **Güvenlik varsayılan açık, özellik varsayılan kapalı.**
- **Migration ve veri dönüşümleri idempotenttir.**
- **PAN/CVV saklanmaz; PIN hiçbir biçimde düz saklanmaz, outbox/feed/denetim kaydına girmez.**
