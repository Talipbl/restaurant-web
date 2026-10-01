# Spec 0001 — Davet linki istek kotası (mini)
<!-- Content in the document language from AGENTS.md; headings, labels and Status values stay English (protocol). -->

- Status: Shipped
  <!-- PR #38 (REST-332 → development), birleştirme `e3f42a1`, Talip, 2026-10-01. -->

- Mode: lite
- Plan: `specs/plans/0001-plan.md`
- Source: REST-332
- Supersedes: —

## Intent
Kiracı onboarding daveti, e-postayla giden tek kullanımlık bir linktir; link açıldığında kiracının
yönetici oturumu başlar. Platform bu adrese gelen istekleri IP başına sınırlamayı amaçlıyor
("onboarding davetleri için ayrı kota"), ancak kota bugün davet linkinin adresine değil wizard
sayfasının adresine uygulanıyor; davet linki adresi hiçbir kotaya girmiyor. Bu değişiklik kotayı
amaçlanan adrese uygular. Token 256 bit rastgele olduğu için tahmin saldırısı pratik değildir;
kazanım, anonim bir ucun sınırsız istekle (veritabanı sorgusu ve log satırı üreterek) yorulmasını
önlemektir. Kota değerleri ve token doğrulama mantığı değiştirilmez.

## Changed behavior
- [x] CB-1 — Aynı IP adresinden bir dakikalık pencere içinde davet linki adresine gelen ilk 10 istek
  işlenir; 11. ve sonraki istekler, token geçerli olsun olmasın, 429 (Too Many Requests) ile reddedilir.
- [x] CB-2 — Pencere dolduktan sonra aynı adresten gelen istek yeniden işlenir.
- [x] CB-3 — Kota IP başınadır: bir adresin kotasını doldurması, başka bir adresten gelen davet
  isteğinin işlenmesini engellemez.
- [x] CB-4 — Kota yüzünden reddedilen istek daveti harcamaz: reddedilen istekte kullanılan geçerli
  token, pencere dolduktan sonra hâlâ bir kez kullanılabilir.
- [x] CB-5 — Davet kotası kendi sayacını kullanır: wizard sayfasına ya da iş API'lerine yapılan
  istekler davet kotasını tüketmez, davet istekleri de onların kotasını tüketmez.
- [x] CB-6 — Davet adresi (`/onboarding`) ve altındaki her yol kotaya girer; eşleşme büyük/küçük
  harfe duyarsızdır ve segment sınırına saygı duyar (`/ONBOARDING/x` girer, `/onboardingx` girmez).

## Preserved behavior
- [x] PB-1 — Kota altında geçerli token ile davet akışı bugünkü gibi çalışır: token harcanır,
  yönetici oturumu açılır ve kullanıcı wizard'a yönlendirilir.
- [x] PB-2 — Kota altında geçersiz, süresi dolmuş ya da kullanılmış token bugünkü tek tip hata
  mesajını gösterir; gerçek neden yalnız loga yazılır.
- [x] PB-3 — İş API'lerinin IP başına dakikada 120 istek kotası değişmez; altyapı uçları
  (kimlik, yapılandırma, sağlık, Swagger) ve CORS ön istekleri kotasız kalır.
- [x] PB-4 — Wizard sayfası adresindeki (`/app/onboarding`) mevcut dakikada 10 istek kotası bu
  değişiklikte olduğu gibi kalır.
- [x] PB-5 — Onboarding zorlama politikasının muaf yol listesi değişmez
  (`OnboardingEnforcementPolicy_Tests` yeşil kalır); davet yolu muafiyet listesinde değildir.

## Out of scope
- Kota değerlerinin (10/dk, 120/dk) değiştirilmesi ya da ayarlanabilir yapılması.
- Wizard sayfası kotasının kaldırılması ya da değiştirilmesi (ayrı karar).
- Vekil sunucu arkasında istemci IP'sinin çözülmesi (`ForwardedHeaders` yapılandırması).
- Token üretimi, doğrulaması, süresi ve tek kullanım mantığı.
- Şube kutusu (`Restaurant.BranchBox`): onboarding bulut akışıdır.

## Clarify decisions (2026-10-01, Talip — önerilerin tamamı onaylandı)
1. Wizard sayfası kotasına bu değişiklikte dokunulmaz (PB-4); kaldırılması ayrı bir iştir.
2. Adres eşleşmesi önek, büyük/küçük harfe duyarsız ve segment sınırına saygılıdır (CB-6).
3. Kanıt biçimi: adres → kota kararı saf bir fonksiyona çıkarılır ve testle kanıtlanır; testin
   gösteremediği uçtan uca kriterler tekrarlanabilir gözlemle kanıtlanır. Ayrıntı planda.
4. İş kaydı ve dal `REST-332`'dir.
5. Onboarding zorlama testinin "davet yolu muafiyet listesinde değil" davranışını sabitlemesi onaylandı (PB-5).

## Observations (plan adım 3 — 2026-10-01, `REST-332` @ `c889752`)

Ortam: `dotnet run --no-build --launch-profile Restaurant.Web` (Development, yerel SQL Server
`RestaurantWeb`), kiracı host'u `yildiz-restoran.localhost:44361`, istemci `curl -k`, istemci IP `::1`.

```
$ for i in 1..11: curl -k -s -o /dev/null -w '%{http_code}' https://yildiz-restoran.localhost:44361/onboarding/gecersiz-token-$i
== 17:46:40 temiz pencere
1:200 2:200 3:200 4:200 5:200 6:200 7:200 8:200 9:200 10:200 11:429

Uygulama logu (aynı aralık):
  "Geçersiz onboarding davet denemesi" satır sayısı: 10   (Neden: NotIssued, IP: ::1)
  429 ile biten davet isteği: GET .../onboarding/gecersiz-token-11 - 429
```

Kota doluyken (17:44:10, önceki denemelerin tükettiği pencere): 11 isteğin 11'i 429, sayfa kodunun
log satırı 0; aynı anda aynı IP'den `/app/onboarding` → 200, `/api/order/orders` → 401 (429 değil).
67 sn sonra (17:45:18) davet isteği yeniden işlendi → 200.

Gözlemin kapsamadıkları: geçerli token ile uçtan uca akış denenmedi (dev verisini değiştirir);
farklı istemci IP'si yerelde denenemedi (testle kanıtlı).

PB-2 gövde gözlemi (2026-10-01 18:47, düzeltme turu, aynı ortam): iki farklı geçersiz token için
yanıt 200 ve 6983 bayt; hata bloğu ikisinde bayt bayt aynı (`cmp`), logda neden `NotIssued`:

```
<div class="onboarding-invite-error">
<h1>Bağlantı geçerli değil</h1>
<p>Bu kurulum bağlantısı geçersiz, süresi dolmuş ya da daha önce kullanılmış.</p>
<p>Yeni bir bağlantı için lütfen yöneticinizle iletişime geçin.</p>
<a href="/Account/Login">Giriş sayfasına dön</a>
</div>
```

Süresi dolmuş ve kullanılmış token çeşitleri gözlenmedi; sayfa üç durumda da aynı `Page()` dalına
düşer ve sayfa kodu bu değişiklikte değişmedi.

## Review & triage (2026-10-01)

Bağımsız inceleme: salt okunur alt ajan, `0686643..0782d4c`. Hüküm: kod spec'i karşılıyor, adım 1
taşıması davranışça eşdeğer, engelleyici kod hatası yok. Ayıklama: Talip (önerilerin tamamı onaylandı).

| # | Bulgu | Karar | Sonuç |
|---|---|---|---|
| B1 | (orta–yüksek, dağıtıma bağlı) Kota anahtarı istemci IP'si; vekil `App:KnownProxies`'e yazılı değilse bütün istemciler tek sayacı paylaşır ve davet linkleri tek istemciyle kilitlenebilir | real | Aşağıda sevk koşulu; `docs/security.md`'ye yazıldı |
| B2 | CB-4 ve PB-1 geçerli token ile gözlenmedi | real | **Dolaylı kanıt kabul edildi** (Talip, 2026-10-01): reddedilen istek sayfa koduna ulaşmıyor (log), `ConsumeAsync`'in tek çağrı yeri sayfa, sayfa ve token kodu diff'te değişmedi |
| B3 | Kriter ↔ kanıt tablosu yok; PB-2 gövdesi kaydedilmemiş | real | Gövde gözlemi yukarıda; tablo VERIFY çıktısı |
| B4 | Kod yorumu "kota ile uç adresi kopmaz" diyordu; sayfanın rotası hâlâ ayrı bir yazı | real | Yorum daraltıldı |
| B5 | Yol haritası planın dosya listesinde yoktu; plan adım 3 ve 4 tek commit'te | real | Plana sapma notu, yol haritası düzeltildi |
| B6 | İstek başına gereksiz nesne ayırma (ölçülmedi) | noise | Etkisi ihmal edilebilir; ölçüm olmadan değişiklik yapılmaz (R-12) |
| B7 | 429 yanıtı gövdesiz ve `Retry-After`'sız | kapsam dışı | Ayrı iş: REST-335 |
| — | İş API önek listesi gerçek rotaların çoğunu kaçırıyor (`api/products`, `api/recipes`, …) | kapsam dışı | Ayrı spec: REST-333; `docs/security.md` ve test yorumu gerçeği söyleyecek şekilde düzeltildi |
| — | `KnownProxies`'te ayrıştırılamayan giriş bütün forwarded başlıklara güven açıyor | kapsam dışı | Ayrı iş: REST-334 |

Düzeltme turunun dar incelemesi (salt okunur alt ajan, 2026-10-01): engelleyici bulgu yok, kod ve
test değişikliği yalnız yorum. Altı doküman bulgusu: vekil koşulunun iki dokümanda farklı ve eksik
yazılması (F1), sevk gözleminin geçme ölçütü (F2), test yorumundaki eksik önek listesi (F3), B1'in
önem derecesi (F5), üretim kodundaki liste yorumu (F6) düzeltildi. F4 ("ayrı iş" satırlarının iş kaydı
numarası yoktu) kapandı: REST-333, REST-334 ve REST-335 açıldı ve tabloya yazıldı.

## Ship condition (B1)

Bu değişiklik, uygulamaya loopback dışı bir adresten bağlanan vekil sunucu (ayrı makine ya da ayrı
konteyner) varken `App:KnownProxies` / `App:KnownNetworks` boşsa **canlıya alınmamalıdır**: bütün
istemciler tek davet sayacını paylaşır.

Canlıya almadan önceki gözlem (sorumlu: Talip; sonuç PR açıklamasına yazılır):
- Üretimde ya da staging'de iki farklı istemciden davet adresine **geçersiz** token ile istek atılır
  (`IP:` alanı yalnız başarısız denemede loga yazılır).
- Geçme ölçütü: logdaki iki "Geçersiz onboarding davet denemesi" satırının `IP:` değerleri birbirinden
  farklıdır ve hiçbiri vekilin adresi değildir.

Bu gözlem henüz yapılmadı; üretim topolojisi bu depodan bilinmiyor.

## Raw observation output (plan adım 3 — kısaltılmamış)

```
== 17:44:10 ilk parti: 11 istek -> https://yildiz-restoran.localhost:44361/onboarding/gecersiz-token-N
1:429 2:429 3:429 4:429 5:429 6:429 7:429 8:429 9:429 10:429 11:429
== ayni pencerede wizard sayfasi (/app/onboarding): 200   is API'si (/api/order/orders): 401
== log: bu parti icin 'Gecersiz onboarding davet denemesi' satirlari: 0
== log: 429 ile biten davet istekleri: gecersiz-token-1 ... gecersiz-token-11 (11 satır)
== 17:45:18 pencere doldu (67 sn sonra): 200
== 17:46:40 temiz pencere: 11 istek -> https://yildiz-restoran.localhost:44361/onboarding/gecersiz-token-N
1:200 2:200 3:200 4:200 5:200 6:200 7:200 8:200 9:200 10:200 11:429
== log: 'Gecersiz onboarding davet denemesi' satir sayisi: 10
[17:46:40 WRN] Geçersiz onboarding davet denemesi. Kiracı: <id>, Neden: NotIssued, IP: ::1
[17:46:41 WRN] Geçersiz onboarding davet denemesi. Kiracı: <id>, Neden: NotIssued, IP: ::1
== log: 429 ile biten davet istekleri:
GET https://yildiz-restoran.localhost:44361/onboarding/gecersiz-token-11 - 429
```

17:44:10 partisinde bütün istekler 429 aldı, çünkü kota IP başınadır ve aynı dakika içinde başka bir
host adına (17:43:42, `talip.localhost`, bilinmeyen kiracı → 404) yapılan 10 istek pencereyi tüketmişti.
Her istek `curl -k -s -o /dev/null -w '%{http_code}' <adres>` ile atıldı; log satırları uygulamanın
konsol çıktısından `grep` ile sayıldı. Ham loglar depoda değildir (geçici dizinde).

## Criterion ↔ evidence (VERIFY — 2026-10-01, QA alt ajanı, HEAD `bba25f5`)

`./scripts/check` bu ağaçta: **CHECK GREEN (13 steps)** — 2305 geçti, 1 atlandı (önceden de atlanan,
bu dalda değişmemiş bir test), 0 başarısız. Adı geçen testler ayrıca çalıştırıldı: 82/82.
Testler `WebRateLimitPolicy_Tests` içindedir (aksi yazılmadıkça).

| Criterion | Evidence | Status |
|---|---|---|
| CB-1 | `Invite_Link_Should_Allow_Ten_Requests_Per_Ip_Then_Reject`, `Invite_Quota_Should_Be_Ten_Per_Minute_Without_Queueing` · gözlem 17:46:40: `1:200 … 10:200 11:429`, log 10 satır | kanıtlı (test); HTTP 429 ve host bağlantısı yalnız gözlem; geçerli token ile gözlenmedi |
| CB-2 | Test yalnız `Window == 1 dk` ayarını doğrular · gözlem: 17:44:10'da 11/11 → 429, 67 sn sonra 17:45:18 → 200 | kanıtlı (gözlem) — zayıf; plan onayında kabul edildi (risk 5) |
| CB-3 | `Invite_Quota_Should_Be_Per_Ip` | kanıtlı (test); gerçek HTTP'de iki farklı IP gözlenmedi (B1'e bağlı) |
| CB-4 | Test ve geçerli token gözlemi yok. Dolaylı: reddedilen 11 istek için sayfa log satırı 0; `ConsumeAsync`'in tek çağrı yeri sayfa; sayfa ve token kodu diff'te yok; `UseRateLimiter` uç yürütmesinden önce | dolaylı — kabul edildi (Talip, 2026-10-01, B2) |
| CB-5 | `Invite_Wizard_And_Api_Should_Not_Consume_Each_Others_Quota`, `Exhausted_Invite_Quota_Should_Not_Block_Wizard_Or_Api`, `Each_Scope_Should_Have_Its_Own_Counter_Per_Ip` · gözlem: kota doluyken wizard 200, API 401 | kanıtlı (test) |
| CB-6 | `Invite_Link_Should_Fall_Into_The_Invite_Quota` (5 yol), `Invite_Quota_Should_Respect_Segment_Boundaries` (4 yol) | kanıtlı (test) |
| PB-1 | Uçtan uca akışın testi ve gözlemi yok. Dolaylı: sayfa ve token kodu diff'te yok; `OnboardingInvite_Tests` 13/13 ve `OnboardingTokenManager_Tests` 16/16 (yönetici düzeyi); kota altındaki istek izin alır | dolaylı — kabul edildi (Talip, 2026-10-01, B2) |
| PB-2 | Gözlem: iki farklı hiç üretilmemiş token → 200, hata bloğu bayt bayt aynı. Süresi dolmuş ve kullanılmış token sayfa düzeyinde gözlenmedi (yönetici testleri `Expired` / `AlreadyConsumed` döndürür, sayfa `!= Valid` için tek dala düşer — kod okuması) | kanıtlı (gözlem) yalnız "geçersiz" çeşidi; diğer iki çeşit dolaylı — kabul edildi (Talip, 2026-10-01) |
| PB-3 | `Api_Quota_Should_Be_One_Hundred_Twenty_Per_Minute_Without_Queueing`, `Api_Should_Allow_One_Hundred_Twenty_Requests_Per_Ip_Then_Reject`, `Application_Api_Should_Fall_Into_The_Api_Quota`, `Infrastructure_And_Pages_Should_Not_Be_Limited`, `Cors_Preflight_Should_Never_Be_Limited`, `Infrastructure_And_Preflight_Should_Never_Be_Rejected` | kanıtlı (test); not: kota fiilen yalnız `api/order`, `api/inventory`, `api/shared` için geçerli (REST-333) |
| PB-4 | `Wizard_Page_Should_Fall_Into_The_Wizard_Quota`, `Wizard_Quota_Should_Be_Ten_Per_Minute_Without_Queueing`, `Wizard_Should_Allow_Ten_Requests_Per_Ip_Then_Reject`, `Wizard_And_Api_Should_Not_Consume_Each_Others_Quota` | kanıtlı (test) |
| PB-5 | `OnboardingEnforcementPolicy_Tests` 27/27; `Everything_Else_Should_Be_Blocked("/onboarding")` · politika ve test dosyası diff'te yok | kanıtlı (test); "liste değişmez"in asıl kanıtı diff |

QA'nın boşluk olarak bildirdikleri (yumuşatılmadan):

1. **Host bağlantısının testi yok** (ayrı iş: REST-336). `WebModule`'den `UseRateLimiter` silinse, sırası değişse ya da
   lambda yanlış yol/IP geçirse bütün testler yeşil kalır; REST-332'nin düzelttiği hatanın uçtan uca
   kanıtı tek seferlik gözlemdir, regresyon koruması yoktur.
2. **Sayfa rotası hâlâ ayrı bir yazı** (`@page "/onboarding/{token}"`, ayrı iş: REST-336); değişirse kota yine sessizce
   hedefini ıskalar ve hiçbir test kırılmaz.
3. **PB-2'nin süresi dolmuş ve kullanılmış çeşitleri** sayfa düzeyinde gözlenmedi; dolaylı kanıt
   (yönetici testleri bu durumları ayırır, sayfa üçü için aynı dala düşer, sayfa kodu değişmedi)
   Talip tarafından 2026-10-01'de kabul edildi.
4. CB-1 geçerli token ile, CB-3 gerçek HTTP'de iki IP ile gözlenmedi.
5. Gözlemlerin ham logları depoda değil; QA onları dosyalardan doğrulayamadı.
6. Build uyarılarında `Scriban 6.3.0` için kritik (NU1904), `AutoMapper` ve `MessagePack` için yüksek
   önemde güvenlik açığı uyarıları var (bu işin kapsamı dışında; `check` yeşilken duruyorlar; ayrı iş: REST-337).

## Definition of Done
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale
- [x] Criterion ↔ evidence table complete for CB-* **and** PB-* (UI: before/after screenshots)
- [x] Learning pass done (`docs/conventions.md` "Öğrenme turu"): pitfall / ADR added, or "nothing new" stated
- [x] Spec moved to `specs/done/` (immutable there)

## Ship record (2026-10-01)
PR #38 ile `development`'a birleştirildi (`e3f42a1`). Birleştirme anında "Ship condition (B1)"
gözlemi bu depoda kayıtlı değildir: koşul, değişiklik **canlıya alınmadan önce** hâlâ geçerlidir ve
REST-332 iş kaydında izlenir. Birleştirmeden önceki son doğrulama: `./scripts/check` yeşil (6 adım,
derleme) ve `./scripts/test` yeşil (11 adım; 2305 geçti, 1 atlandı, 0 başarısız).

## Scorecard (pilot — sevkte dolduruldu, 2026-10-01)
| Metric | Value |
|---|---|
| Spec revisions | 1 — taslaktan onaya geçerken CB-6 eklendi ve açık sorular karara bağlandı; kriterler sonra değişmedi |
| Fix rounds | 2 — birinci tur B1–B5; dar yeniden inceleme altı doküman bulgusu çıkardı, ikinci turda düzeltildi. İkisi de yalnız yorum ve doküman; davranış değişikliği gerektiren bulgu çıkmadı |
| Review findings: real / noise | 11 gerçek / 1 gürültü (ilk inceleme 5/1, dar inceleme 6/0). Ayrıca kapsam dışı 3 bulgu ve QA'nın 2 boşluğu ayrı işe çevrildi: REST-333…REST-337 |
| Regressions introduced | 0 (bilinen) — tam test koşusu birleştirmeden önce yeşildi |
| Bugs escaped to production | Henüz bilinmiyor — değişiklik bu kayıt yazılırken canlıya alınmamıştı |

Süreç notu (pilot): spec'ten birleştirmeye tek gün. Tam kontrol o sırada ~10 dk sürüyordu ve dört kez
çalıştı; bu, `scripts/check`'in derlemeye daraltılmasına yol açtı (`docs/decisions/0005`). Sürecin
yakaladıkları: yapanın yazdığı iki yanlış doküman cümlesi, bir yanıltıcı test yorumu, vekil arkasında
ortak sayaç riski ve kapsam dışı beş açık.
