# ADR 0014 — ANEW süreci bağlam boyuna göre sadeleştirildi

- Status: Accepted — inceleme, triyaj ve birleşik inceleme + doğrulama maddeleri ADR 0015 ile değişti; ajan, brief ve devir maddeleri ADR 0017 ile kalktı
- Date: 2026-10-23

## Context
90 günlük oturum analizinde maliyetin %68'i önbellekten okumadan geliyordu. Harcamanın %65'i bağlamı
400 bin token'ı aşan çağrılardaydı. Opus ile Sonnet'te önbellek okumanın fiyatı aynıdır. Bu yüzden
maliyeti model seçimi değil, her çağrıya taşınan bağlamın boyu belirler.

Ölçülen kaynaklar:
- Plan dosyası iş boyunca büyüyordu. `0016-plan.md` 119 KB'a ulaştı: "Build sapmaları" 39 KB,
  inceleme triyajı 25 KB, VERIFY 15 KB. Devir yalnız plan dosyasıyla yapıldığı için her BUILD
  dilimi, her düzeltme turu ve her inceleme bu dosyayı baştan okudu.
- Her alt ajan bir okuma zinciriyle başlıyordu: rol belgesi, `segments.md`, `orchestration.md`,
  15 KB'lık `conventions.md`. Developer rolü "bütün `docs/`" diyordu (~90 KB).
- 0016'da 42, 0017'de 49 kabul kriteri vardı. "Her kriterde tek koşul" kuralı kriter sayısını
  artırıyordu. Her kriter test eşlemesine, incelemeye ve kanıt tablosuna bir satır ekliyordu.
- REVIEW `xhigh`, riskli işte `max` ile çalışıyordu. REST-323'te PLAN `max` ile 400 bin bağlama çıktı.
- Süreç beş belgede anlatılıyordu ve strict mod metinlerini de taşıyordu; proje yalnız lite kullanıyor.
- `MEMORY.md` 14 KB'tı. Tuzakların çoğu hem bellekte hem `docs/pitfalls.md`'de duruyordu.

## Decision
Orkestratör her ajana yalnız brief'te listelediği dosyaları verir. İş dosyaları ayrılır: plan,
her dilimde üzerine yazılan en fazla 30 satırlık devir notu, inceleme raporu ve kanıt tablosu
ayrı dosyalardır. Onaylı sapma planın kendisine işlenir ve listede tek satır olur.

Buna ek olarak:
- Ajan tanımları kendi kendine yeter. Ajanlar rol belgelerini ve `orchestration.md`'yi okumaz.
- Yazım kuralları `docs/writing.md`'ye ayrılır. Kod yorumu kuralları `docs/conventions.md`'de kalır.
- Bir spec en fazla 15 kabul kriteri taşır. Aynı testle kanıtlanan koşullar tek kriterde kalabilir.
- REVIEW `high` ile çalışır, riskli işte `xhigh` ile. `max` kullanılmaz.
- Riski olmayan küçük işte inceleme ve doğrulama tek bağımsız ajanda yapılır.
- Süreç belgeleri lite moda indirilir. Bellekte, `docs/pitfalls.md`'de bulunan tuzaklar tutulmaz.

## Consequences
- Her dilimin başlangıç bağlamı küçülür. Tahmin (Varsayım): dilim başına 20–35 bin token, ajan
  başına 10–25 bin token. Gerçek etkiyi sıradaki iki işin `session_cost.py` ölçümü gösterir.
- Bir işin geçmişi tek dosyada okunmaz. Ayrıntı commit'lerde, diff'te ve inceleme dosyalarındadır.
- 15 kriter sınırı büyük işleri iki spec'e böler. Bu, onay noktası sayısını artırır.
- Birleşik inceleme + doğrulama, düşük riskli işte doğrulamayı yapan bağımsız ikinci göz sayısını
  bire indirir. Kural 3 korunur: inceleyen ajan üreten değildir.
- Süreç ANEW şablonundan uzaklaşır. Değişiklikler şablona aday olarak bildirilir.

## Alternatives considered
- **Modeli Sonnet'e indirmek:** önbellek okuma fiyatı aynı olduğu için en fazla ~%16 kazandırır.
- **Plan dosyasını klasöre taşımak (`specs/plans/NNNN/`):** `scripts/doctor` ve komutlar
  `NNNN-plan.md` yolunu okuyor. Kardeş dosyalar aynı kazancı yol değiştirmeden verir.
- **Rol belgelerini silmek:** `scripts/doctor` bunları istiyor ve segment komutları elle
  çalıştırıldığında hâlâ kullanılıyor. Belgeler kalır, ajanlar okumaz.

## Revisit triggers
- Sıradaki iki işte kabul kriteri başına maliyet taban ortancanın (~$1,1) altına inmezse.
- Birleşik inceleme + doğrulama yapılan bir işte teslimden sonra kabul kriteri hatası çıkarsa.
- 15 kriter sınırı bölünemeyen bir işi zorla bölerse.
