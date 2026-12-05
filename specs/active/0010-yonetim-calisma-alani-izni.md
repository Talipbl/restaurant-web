# Spec 0010 — Yönetim çalışma alanı giriş izni

- Status: In progress
- Approved by / on: Talip, 2026-10-10 (iki karar: izni yalnız admin rolü otomatik alır, kiracı rolleri işletme yöneticisinden alır · izin yalnız kiracı tarafında tanımlanır)
- Mode: lite
- Plan: `specs/plans/0010-plan.md`
- Source: REST-357 (frontend tarafı FED-190, epic FED-187)

## Intent

İşletme, garson ve kasiyer gibi operasyon personelinin yönetim ekranlarına (genel bakış, ürün,
rapor, ayar, kullanıcı yönetimi) girmesini tek bir izinle sınırlamak istiyor. Frontend bu izne
bakarak kullanıcıya yönetim ekranlarını açar ya da onu operasyon ana ekranına yönlendirir. Bu iş
yalnız izni tanımlar ve mevcut kiracılarda kime verileceğini belirler. Mevcut uç noktaların
yetkilendirmesi değişmez: her uç bugün olduğu gibi kendi izniyle korunur. Lojistik ekranları için
ayrı izin tanımlanmaz.

## Terimler

- **Yönetim çalışma alanı:** frontend'in yönetim grubuna koyduğu ekranların tümü (genel bakış,
  ürün ve fiyat, stok yönetimi, raporlar, ayarlar, kullanıcı ve rol yönetimi). Operasyon ekranları
  (POS, masalar, mutfak, siparişler, kasa) ve lojistik ekranları bu gruba girmez.
- **Yönetim giriş izni:** `Shared.Workspaces.Management`. Kullanıcının yönetim çalışma alanına
  girip giremeyeceğini söyler.
- **Admin rolü:** ABP'nin her kiracıda oluşturduğu `admin` adlı rol.
- **Kiracı rolü:** kiracının kendi tanımladığı her rol (ör. "Müdür", "Garson").

## Requirements

**R1 — İzin tanımı.** `Shared` izin grubunda `Workspaces` üst izni ve onun altında
`Shared.Workspaces.Management` izni tanımlanır. İzin yalnız kiracı tarafında görünür; host rol
yönetiminde listelenmez.

**R2 — Görünen ad.** Üst iznin ve yönetim giriş izninin rol yönetim ekranındaki adı tr, en ve ru
dillerinde tanımlıdır.

**R3 — Admin rolü.** Veritabanı güncellemesi (migration + seed) bir kiracı için çalıştığında o
kiracının admin rolü yönetim giriş iznine sahip olur. Yeni açılan kiracıda da aynı sonuç oluşur.

**R4 — Kiracı rolleri.** Veritabanı güncellemesi ve yeni kiracı açılışı, admin rolü dışındaki
hiçbir kiracı rolüne yönetim giriş iznini vermez. Kiracı rolleri izni yalnız işletme
yöneticisinin rol yönetiminden vermesiyle alır. Gerekçe: izni bütün rollere dağıtmak garson
rollerine de verir ve kısıtlama işletme elle kaldırana kadar çalışmaz. Bedel: frontend
yönlendirmesi yayınlandığında admin olmayan müdür rolleri, izin verilene kadar yönetim
ekranlarına giremez; bu adım yayın notuna yazılır.

**R5 — Şube kutusu.** İzin şube kutusunda da tanımlıdır. Bulutta bir role verilen yönetim giriş
izni, kimlik senkronu kutuya indiğinde kutudaki aynı role de verilmiş olur.

**R6 — Frontend'e açıklık.** Oturum açmış kullanıcının yönetim giriş iznine sahip olup olmadığı,
frontend'in izinleri okuduğu mevcut uygulama yapılandırması yanıtında görünür. Yeni uç açılmaz.

**R7 — Mevcut yetkilendirme korunur.** Hiçbir mevcut uç noktanın yetki koşulu değişmez. Yönetim
giriş izni olmayan ama bir ucun kendi iznine sahip kullanıcı o ucu bugünkü gibi çağırabilir.

## Constraints & out of scope

- Kapsam dışı: frontend yönlendirmesi ve "Yönetim paneli" butonu (FED-190).
- Kapsam dışı: lojistik ekranları için izin.
- Kapsam dışı: uç noktaların bu izinle ek olarak korunması (R7).
- Veritabanı şeması değişmez; yeni migration yazılmaz.

## Acceptance criteria

- [ ] AC-1 — Kiracı rol yönetiminde "Shared" grubunda yönetim giriş izni listelenir.
- [ ] AC-2 — Host rol yönetiminde yönetim giriş izni listelenmez.
- [ ] AC-3a — Kiracı Türkçe arayüzde iznin adını Türkçe görür.
- [ ] AC-3b — Kiracı İngilizce arayüzde iznin adını İngilizce görür.
- [ ] AC-3c — Kiracı Rusça arayüzde iznin adını Rusça görür.
- [ ] AC-4 — Var olan bir kiracı için veritabanı güncellemesi çalıştıktan sonra o kiracının admin
      rolü yönetim giriş iznine sahiptir.
- [ ] AC-5 — Yeni açılan kiracının admin rolü yönetim giriş iznine sahiptir.
- [ ] AC-6 — Veritabanı güncellemesi aynı kiracı için ikinci kez çalıştığında admin rolünde izin
      kaydı çoğalmaz ve hata oluşmaz.
- [ ] AC-7 — Yönetim giriş izni verilmiş kullanıcının uygulama yapılandırması yanıtında izin
      `true` olarak görünür.
- [ ] AC-8 — Yönetim giriş izni verilmemiş kullanıcının uygulama yapılandırması yanıtında izin
      `true` olarak görünmez.
- [ ] AC-9 — Bulutta bir role verilen yönetim giriş izni, kimlik senkronu kutuya indikten sonra
      kutudaki aynı rolde bulunur.
- [ ] AC-10 — Yönetim giriş izni olmayan, `Order.Orders.ViewOrderReport` iznine sahip kullanıcı
      adisyon denetim raporu ucunu çağırdığında bugünkü yanıtı alır (R7).
- [ ] AC-11 — Var olan bir kiracı için veritabanı güncellemesi çalıştıktan sonra, admin olmayan
      ve güncellemeden önce yönetim giriş izni taşımayan bir kiracı rolü izni hâlâ taşımaz.
- [ ] AC-12 — İşletme yöneticisi izni bir kiracı rolüne verdikten sonra o roldeki kullanıcının
      uygulama yapılandırması yanıtında izin `true` olarak görünür.

## Definition of Done
- [ ] Every acceptance criterion mapped to proof (test or reproducible observation)
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale
- [ ] Docs / ADRs updated if behavior or architecture changed
- [ ] Learning pass done (`docs/conventions.md` "Öğrenme turu"): pitfall / ADR added, or "nothing new" stated
- [ ] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | |
| Fix rounds | |
| Review findings: real / noise | |
| Regressions introduced | |
| Bugs escaped to production | |
