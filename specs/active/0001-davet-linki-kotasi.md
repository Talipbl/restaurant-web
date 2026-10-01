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
