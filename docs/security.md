# Security

> Her planın ve her incelemenin uyması gereken taban kurallar. Gerekçeler ADR.md'dedir.

## Secrets
- Secrets never enter the repo, specs, prompts, or chat.
- Agents never print secret values, even when debugging.
- Kutunun kalıcı credential'ının tek kaynağı kurulum kökündeki `identity/branchbox-identity.json`'dır;
  `appsettings.json`'a credential yazılmaz. Updater veritabanı parolasını komut satırından almaz, yazdırmaz.
- Release imza özel anahtarı yalnız release ortamındadır; depoya ve kurulum köküne girmez.
- PIN, PIN hash'i ve credential outbox'a, change-feed'e, loga ve denetim kaydına girmez
  (ilgili uçlarda `[DisableAuditing]`). PAN/CVV saklanmaz. Parola hash'i kutuya replike edilmez.

## Input & output
- İş hataları `*ErrorCodes` ile döner; iç ayrıntı ve sır hata mesajına sızmaz.
- Normalizasyon uygulamada yapılır (`ToUpperInvariant`); ham SQL'de literal kullanılır.
- `ForwardedHeaders` güven listeleri temizlenip boş bırakılmaz (host spoofing).
- Antiforgery: header `RequestVerificationToken`; bearer token filtreyi atlar.
- İstek kotası kararı (hangi adres hangi kotaya düşer) `WebRateLimitPolicy`'dedir
  (`Restaurant.Shared.AspNetCore`): davet linki ve wizard IP başına 10/dk; önek listesindeki iş API'leri
  120/dk; şube kutusunun olay ucu (`api/sync/events`) ayrı sayaçla IP başına 120/dk; listede olmayan
  her yol kotasızdır. **Liste eksiktir:** fiilen yalnız `api/order`, `api/inventory`, `api/shared` ve
  `api/sync/events` sınırlıdır; `api/products`, `api/recipes`, `api/menus`, `api/campaigns`,
  `api/modifier-groups`, `api/devices`, `api/sync` (komut ucu), `api/host`, `api/order-admin` ve
  `api/onboarding` kotasızdır (REST-332 incelemesi; düzeltmesi ayrı iş). Yeni bir anonim uç ya da modül
  öneki eklerken burada sınıflandır ve `WebRateLimitPolicy_Tests`'e ekle.
- Kota anahtarı istemci IP'sidir (`RemoteIpAddress`). Uygulamaya loopback dışı bir adresten bağlanan
  vekil sunucu (ayrı makine ya da ayrı konteyner) `App:KnownProxies` / `App:KnownNetworks`'e
  yazılmamışsa bütün istemciler vekilin IP'siyle tek sayacı paylaşır: tek bir istemci herkesin kotasını
  tüketebilir. İki liste de boşken yalnız loopback'ten gelen vekile güvenilir. Kota eklenen her uç bu
  ayara bağımlıdır.

## AuthN / AuthZ
- **Kiracıya sızıntı = P0.** Kiracı veya şube sınırını delen her bulgu özellik işinden önce düzeltilir.
- İzolasyon framework seviyesinde zorlanır: kiracı için ABP `IMultiTenant`, şube için
  `OrganizationUnitFilteredDbContext` global query filter'ı. Filtreyi atlamak bilinçli
  `IgnoreQueryFilters`/`IDataFilter.Disable` ister ve incelemede gerekçesi sorulur.
- `ICurrentOrganizationUnit` Singleton + AsyncLocal'dır; Scoped'a çevirmek herkese ilk isteğin şubesini gösterir.
- Tenant resolver'lar `UseUnitOfWork`'ten önce çalışır; `TenantResolutionGuardMiddleware` kimlik
  doğrulamayı ezen kiracı çözümlemesini engeller.
- **Şube LAN'ı güvenilir ağ değildir.** Kutunun HTTP yüzeyi derleme zamanında daraltılır
  (`*.BranchBox.HttpApi`); `ApiAllowListMiddleware` default-deny ikinci savunma hattıdır. Bir ucu
  kutu dilimine eklemek onu şube LAN'ına açmaktır.
- Host yürütme uçları `api/host/...` altındadır ve kutuda açılamaz.
- Bir ucu ya da ara katmanı taşırken korumaları da taşı: öznitelikler (`[DisableAuditing]`,
  `[AllowAnonymous]`), izin politikası, claim katkı sağlayıcısı ve o korumayı doğrulayan test.
- Bir bypass bayrağı guard'ın tamamını değil yalnız hedeflenen kuralı atlamalıdır.

## Dependencies
- Yeni bağımlılık eklemek plan onayında açıkça yazılır (ne, neden, lisans, bakım durumu, bilinen açık).
- Bilinen açıklı pakete bağlanan kütüphane alınmaz (emsal: Certes yerine kendi ACME alt kümemiz).
- Mevcut paket güvenlik uyarıları ve çevresel test engelleri gizlenmez; sonuçta belirtilir.

## Review lens
Security is a mandatory dimension of every independent review (see `prompts/review.md`), not a
separate afterthought phase.
