# Architecture

> Bu dosya özet ve yön levhasıdır. Mimari kararların gerekçesi **[ADR.md](../ADR.md)**'dedir
> (2026-10-01 öncesinin tarihsel tabanı); sonraki kararlar `docs/decisions/` altındadır. Bu dosya
> onlarla çelişirse karar kayıtları, karar kayıtları kodla çelişirse **kod** haklıdır — çelişkiyi
> görünce dur ve bildir (R-10).

## System overview

Restaurant.Web çok kiracılı (multi-tenant), çok şubeli bir restoran işletme platformudur: ürün ve
reçete yönetimi, stok ve mal kabul, sipariş/adisyon, kasa ve gün sonu, raporlama, kiracı
onboarding'i ve şube bazlı güvenlik (PIN, oturum kilidi).

Mimari stil **modüler monolit**tir: ABP Framework (.NET 10) üzerinde yedi iş modülü, tek fiziksel
şema ve tek migration seti. Aynı modülleri iki host çalıştırır: bulut (`apps/Restaurant.Web` — REST
API, `/app` altında React SPA, yalnız `/Account/*` için Razor) ve şube kutusu
(`apps/Restaurant.BranchBox` — şube LAN'ında çevrimdışı çalışan ikinci host). Kutu ayrı bir uygulama
değildir; sipariş, KDV, kampanya ve stok kuralları tek kod tabanında kalır ki bulut ile şube
arasında para farkı oluşmasın (ADR.md "Kutu ayrı bir uygulama değildir").

React arayüzü ayrı depodadır (`restaurant-web-ui`); arayüz işleri FED projesinde açılır.

## Modules / components and ownership

| Module | Single responsibility | Owns |
|---|---|---|
| `modules/restaurant.shared` | Çekirdek: diğer bütün modüllerin dayandığı ortak alan | Kiracı profili, şube (OU) bağlamı, güvenlik (PIN, oturum kilidi), onboarding, ayarlar, iş günü, kasa oturumu, ortak raporlama |
| `modules/restaurant.product` | Katalog | Ürün, varyant, fiyat, barkod, kategori, departman, menü, kampanya, modifiye |
| `modules/restaurant.recipe` | Reçete | Reçete ve reçete sürümleri |
| `modules/restaurant.inventory` | Stok ve satınalma | Hammadde, stok hareketi, mal kabul, sayım, transfer, üretim, tedarikçi iadesi (yazma otoritesi: `INVENTORY-AUTHORITY.md`) |
| `modules/restaurant.order` | Satış | Sipariş/adisyon, sipariş satırı, ödeme, masa, sipariş sahipliği |
| `modules/restaurant.device` | Şube kutusu ve donanım kaydı | `BranchBox`, donanım terminali, cihaz, cihaz komut kuyruğu, sürüm dağıtımı, LAN sertifikası, kanal sağlığı |
| `modules/restaurant.sync` | Şube–bulut senkronu (modüller üstü) | Kanallar (katalog, kimlik, yapılandırma, tanım), outbox/replay, başlangıç paketi |
| `persistence/Restaurant.Persistence` | Tek fiziksel şema | `WebDbContext` ve tek migration seti (iki host da bunu kullanır) |
| `apps/Restaurant.Web` | Bulut host'u | İstek hattı, design-time factory, `--migrate-database` akışı |
| `apps/Restaurant.BranchBox*` | Kutu host'u ve yardımcıları | Kutu istek hattı, Bootstrapper, Updater, UpdateAgent |

Her modül klasik dikey dilimdir (`Domain.Shared / Domain / Application.Contracts / Application /
EntityFrameworkCore / HttpApi`) ve kendi `*.Tests` projesini taşır. Kutuya açılan HTTP yüzeyi ayrı
`*.BranchBox.HttpApi` projelerindedir.

Ayrıntılı kaynaklar: şube kutusunun bütün hikâyesi `KUTU-REHBERI.md`; senkron kanalları
`modules/restaurant.sync/*.md`; kurulum ve dağıtım `README.md` ile `etc/branchbox/*.md`.

## Communication rules

- Bağımlılık yönü tek yönlüdür: `apps → modules → restaurant.shared`.
- Modüller birbirine doğrudan bağlanmaz; `restaurant.shared` sözleşmeleri veya ABP event bus kullanılır.
- Tek istisna `restaurant.sync`'tir: `product`, `order`, `device` ve `shared`'a bağımlıdır; hiçbir
  modül `sync`'i tanımaz.
- Modüller kendi `I*DbContext` arayüzüne karşı yazılır; çalışma zamanında tek `WebDbContext`
  hepsini `[ReplaceDbContext]` ile üstlenir.
- İş kuralı `*Manager` domain servisindedir; AppService orkestrasyon ve erişim sınırıdır.
- Bulut kutuya bağlanmaz ve komut itmez; kutu çeker (hedef durum, katalog, kimlik, yapılandırma).

## Forbidden dependencies (make them testable)

- Bir modül başka bir modülü (shared dışında) doğrudan referanslamaz; hiçbir modül `restaurant.sync`'e bağımlı olmaz.
- Host veya kutu için ikinci bir DbContext ya da migration seti açılmaz.
- `ICurrentOrganizationUnit` ve benzeri EF query-filter bağlamları Singleton + AsyncLocal kalır; Scoped yapılmaz.
- Yönetim controller'ları kutunun sürecine girmez: kutu yalnız `*.BranchBox.HttpApi` dilimlerini
  referanslar. Zorlayan test: `BranchBoxRouteContract_Tests` (kutunun fiilî route tablosu).
- Host yürütme uçları yalnız `api/host/...` öneki altındadır; kutunun beyaz listesine girmez.
- Sınıflandırılmamış entity başlangıç paketine giremez (`BootstrapSectionRegistry`, default-deny);
  sınıflandırılmamış event handler replay'de host'u açtırmaz (`SyncReplayRegistry` / `ReplayBehavior`).
- Conventional auto-routing kapalıdır: AppService yazmak endpoint üretmez; controller
  `*.HttpApi/Controllers` altında elle yazılır.

## Deliberately out of scope

- Ayrı `HttpApi.Host` yok; modüller fiziksel olarak ayrılıp ayrı deploy edilmez.
- Kutuda başka şubenin verisi, konsolide raporlama, katalog/fiyat/reçete/kullanıcı yönetimi yok.
- Yeni Razor ekranı yazılmaz; yeni ekranlar yalnız React'tedir.
- Açık maddeler (ödeme adaptörü sözleşmesi, kutunun kapattığı günün raporunun kanonikliği): ADR.md "Açık maddeler".
