# Spec 0001 — Davet linki istek kotası (mini)
<!-- Content in the document language from AGENTS.md; headings, labels and Status values stay English (protocol). -->

- Status: In progress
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
- [ ] CB-1 — Aynı IP adresinden bir dakikalık pencere içinde davet linki adresine gelen ilk 10 istek
  işlenir; 11. ve sonraki istekler, token geçerli olsun olmasın, 429 (Too Many Requests) ile reddedilir.
- [ ] CB-2 — Pencere dolduktan sonra aynı adresten gelen istek yeniden işlenir.
- [ ] CB-3 — Kota IP başınadır: bir adresin kotasını doldurması, başka bir adresten gelen davet
  isteğinin işlenmesini engellemez.
- [ ] CB-4 — Kota yüzünden reddedilen istek daveti harcamaz: reddedilen istekte kullanılan geçerli
  token, pencere dolduktan sonra hâlâ bir kez kullanılabilir.
- [ ] CB-5 — Davet kotası kendi sayacını kullanır: wizard sayfasına ya da iş API'lerine yapılan
  istekler davet kotasını tüketmez, davet istekleri de onların kotasını tüketmez.
- [ ] CB-6 — Davet adresi (`/onboarding`) ve altındaki her yol kotaya girer; eşleşme büyük/küçük
  harfe duyarsızdır ve segment sınırına saygı duyar (`/ONBOARDING/x` girer, `/onboardingx` girmez).

## Preserved behavior
- [ ] PB-1 — Kota altında geçerli token ile davet akışı bugünkü gibi çalışır: token harcanır,
  yönetici oturumu açılır ve kullanıcı wizard'a yönlendirilir.
- [ ] PB-2 — Kota altında geçersiz, süresi dolmuş ya da kullanılmış token bugünkü tek tip hata
  mesajını gösterir; gerçek neden yalnız loga yazılır.
- [ ] PB-3 — İş API'lerinin IP başına dakikada 120 istek kotası değişmez; altyapı uçları
  (kimlik, yapılandırma, sağlık, Swagger) ve CORS ön istekleri kotasız kalır.
- [ ] PB-4 — Wizard sayfası adresindeki (`/app/onboarding`) mevcut dakikada 10 istek kotası bu
  değişiklikte olduğu gibi kalır.
- [ ] PB-5 — Onboarding zorlama politikasının muaf yol listesi değişmez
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
| B7 | 429 yanıtı gövdesiz ve `Retry-After`'sız | kapsam dışı | Ayrı iş |
| — | İş API önek listesi gerçek rotaların çoğunu kaçırıyor (`api/products`, `api/recipes`, …) | kapsam dışı | Ayrı spec; `docs/security.md` ve test yorumu gerçeği söyleyecek şekilde düzeltildi |
| — | `KnownProxies`'te ayrıştırılamayan giriş bütün forwarded başlıklara güven açıyor | kapsam dışı | Ayrı iş |

Düzeltme turunun dar incelemesi (salt okunur alt ajan, 2026-10-01): engelleyici bulgu yok, kod ve
test değişikliği yalnız yorum. Altı doküman bulgusu: vekil koşulunun iki dokümanda farklı ve eksik
yazılması (F1), sevk gözleminin geçme ölçütü (F2), test yorumundaki eksik önek listesi (F3), B1'in
önem derecesi (F5), üretim kodundaki liste yorumu (F6) düzeltildi. F4 (aşağıdaki "ayrı iş" satırlarının
iş kaydı numarası yok) açık: kayıtlar açılınca buraya yazılır, spec `specs/done/`'a o numaralarla taşınır.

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

## Definition of Done
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale
- [ ] Criterion ↔ evidence table complete for CB-* **and** PB-* (UI: before/after screenshots)
- [ ] Learning pass done (`docs/conventions.md` "Öğrenme turu"): pitfall / ADR added, or "nothing new" stated
- [ ] Spec moved to `specs/done/` (immutable there)

## Scorecard (pilot — fill at ship)
| Metric | Value |
|---|---|
| Spec revisions | |
| Fix rounds | |
| Review findings: real / noise | |
| Regressions introduced | |
| Bugs escaped to production | |
