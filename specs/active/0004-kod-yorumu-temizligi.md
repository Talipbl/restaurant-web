# Spec 0004 — Kod yorumlarının temizliği (mini)

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0004-plan.md`
- Source: kullanıcı isteği, 2026-10-06 (Jira kaydı yok; yalnız yorum değiştiren iş belge işi sayılır, `docs/git.md` → Branching)
- Supersedes: —

## Intent

Kod yorumlarının bir kısmı ancak Jira kaydı ya da spec açılınca anlaşılıyor; bir kısmı da kayıt
kapandıktan sonra yanlış bilgi veriyor. Bu iş, mevcut yorumları `docs/conventions.md` → "Kod
yorumları" kurallarına (KY1–KY6) göre yeniden yazar. Ürünün davranışı değişmez; yalnız yorum
metni değişir.

## Terimler

- **Kapsamdaki dosyalar:** `*.cs`, `*.ps1`, `*.psm1`, `*.csproj`, `*.props`, `*.targets`, `*.sql`.
  `docs/` ve `specs/` klasörleri kapsam dışıdır.
- **Yorum bloğu:** art arda gelen yorum satırları (`//`, `///`, `#`, `/* */`, `<!-- -->`). Araya
  kod satırı ya da yorum olmayan boş satır girince blok biter.
- **Metin satırı:** yorum bloğunda boş olmayan ve yalnız etiket (`<summary>`, `<para>`) taşımayan satır.
- **İş anahtarı:** Jira anahtarı, `REST-NNN` ya da `FED-NNN` biçiminde.
- **Geçici-durum notu:** KY5 biçimindeki yorum: "Geçici: <ne yapılıyor>. <anahtar> kapanınca <ne kaldırılır>."

## Changed behavior

Başlangıç değerleri `DEV` dalının 29694ab commit'inde ölçüldü (2026-10-06).

- [ ] CB-1 — Kapsamdaki dosyalarda iş anahtarı geçen her yorum bloğu bir geçici-durum notudur.
  Başlangıç: 676 dosyada 1.541 blok, hiçbiri bu biçimde değil.
- [ ] CB-2 — Kapsamdaki dosyalarda hiçbir yorum spec ya da plan kodu içermez: `CB-n`, `PB-n`,
  `AC-n`, `K1`–`K9`, "Faz n", "kabul kriteri n", "spec NNNN", "plan NNNN", "karar (x)".
  Başlangıç: 142 dosyada 235 blok.
- [ ] CB-3 — Kapsamdaki dosyalarda 8'den fazla metin satırı içeren yorum bloğu kalmaz.
  Başlangıç: 87 dosyada 95 blok.
- [ ] CB-4 — "henüz", "bugün", "şu an" ya da "gelene kadar" geçen hiçbir yorum satırı kodun ya da
  projenin durumunu anlatmaz. Geçici-durum notu ve bir nesnenin yaşam döngüsünü anlatan satır
  ("henüz aktive edilmemiş kutu") bu kriterin dışındadır. Başlangıç: 142 satır, sınıflandırılmadı.
- [ ] CB-5 — Hiçbir yorum satırı kodda yapılmış bir değişikliği anlatmaz (KY3). Gözden geçirilecek
  satırlar: "eskiden", "önceden", "yoktu", "regresyon", "artık" ya da "<anahtar> öncesi/sonrası"
  geçenler. Başlangıç: 253 satır, sınıflandırılmadı.
- [ ] CB-6 — `scripts/comment-audit` komutu CB-1, CB-2 ve CB-3'ün sayılarını ve CB-4 ile CB-5 için
  gözden geçirilecek satırların listesini verir. Komut derleme ve test çalıştırmaz;
  `scripts/check` komutunun adımı değildir.
- [ ] CB-7 — İş anahtarı ön eklerini mekanik olarak kaldıran commit `.git-blame-ignore-revs`
  dosyasında listelenir. `git blame --ignore-revs-file .git-blame-ignore-revs` o commit'i atlar.

## Preserved behavior

- [ ] PB-1 — Değişen her satır bir yorum satırı ya da boş satırdır. Kod, test adı, assert, test
  verisi, hata mesajı ve log metni değişmez.
- [ ] PB-2 — `scripts/check` yeşildir.
- [ ] PB-3 — `scripts/test` yeşildir ve geçen test sayısı işe başlamadan önceki koşuyla aynıdır.
- [ ] PB-4 — Silinen ya da kısaltılan bir yorumdaki kural, gerekçe ya da tuzak kaybolmaz: yeni
  yorumda, `docs/pitfalls.md` dosyasında ya da bir ADR'de bulunur. Koddan okunabilen anlatım ve
  kodun geçmişi bu kriterin dışındadır.

## Out of scope

- Yanlış bilgi veren 4 yorum. Bunlar ayrı bir commit'le, bu işten önce düzeltilir.
- Test doğrulama mesajlarında, hata mesajlarında ve log metinlerinde geçen iş anahtarları
  (ör. "(bkz. REST-325)"). Bunlar yorum değil metindir; değiştirmek kodu değiştirir.
- Migration adları ve test verisindeki sabitler (`docs/conventions.md` → Naming).
- `*.md` belgeleri (kök dizindeki, modül klasörlerindeki, `docs/` ve `specs/` altındakiler).
- Davranış değiştiren düzeltmeler. Örnek: `VerifiedTenantDomainLookup_Tests` içindeki yardımcının
  durumu EF üzerinden değil `TenantDomain.RecordVerificationAttempt` ile yazması. Böyle bir
  düzeltme gerekirse ayrı bir iş kaydı açılır.
- KY1–KY6'ya aykırı olmayan yorumların dil ve üslup düzeltmesi (ör. büyük harfle vurgu).

## Riskler

- Öneri: İş, REST-341 `DEV`'e birleştirildikten sonra başlar. Gerekçe: iş yaklaşık 680 dosyaya
  dokunur ve REST-341'in commit edilmemiş değişikliğiyle aynı modüllerde çakışır.
- Öneri: Elle yeniden yazılan bloklar modül başına ayrı commit olur; iş anahtarı ön eklerinin
  mekanik temizliği en sonda tek commit olur. Gerekçe: inceleme modül başına yapılabilir ve
  mekanik commit `git blame` çıktısından çıkarılabilir (CB-7).
- Öneri: Yorum ile kod çelişirse yorum koda göre yazılır ve çelişki inceleme raporuna eklenir.
  Kod yanlış görünüyorsa ayrı bir hata kaydı açılır; bu işte kod değişmez (PB-1).

## Definition of Done
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale
- [ ] Criterion ↔ evidence table complete for CB-* **and** PB-*
- [ ] Learning pass done (`docs/conventions.md` "Öğrenme turu"): pitfall / ADR added, or "nothing new" stated
- [ ] Spec moved to `specs/done/` (immutable there)
