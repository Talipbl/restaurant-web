# ADR 0008 — Spec, plan, ADR ve kullanıcıyla yazışma için STE'den uyarlanmış yazım kuralları

- Status: Accepted
- Date: 2026-10-06

## Context
ASD-STE100 (Simplified Technical English), havacılık bakım belgelerinin tek anlamla okunması için
yazılmış, kontrollü bir İngilizce standardıdır. Yazım kuralları ve onaylı bir sözlük içerir. Bu
repoda belgeler ve sohbet Türkçedir (`docs/conventions.md` → Language), süreç belgeleri ve kod ise
İngilizcedir. Bu yüzden STE olduğu gibi uygulanamaz.

KUTU-REHBERI.md üzerinde yapılan örnek denetim şunu gösterdi:
- STE'nin cümle uzunluğu kuralı burada işe yaramıyor. Yaklaşık 700 cümleden yalnız 4'ü 25 kelimeyi aşıyor.
- Asıl sorunlar terim tutarsızlığı ve nesnesi ya da yeri belli olmayan eylemler. Örnek: "işaret"
  kelimesi komşu iki satırda iki ayrı dosyayı gösteriyor; biri "silme", öbürü "sil" diyor.

Spec 0002'nin kanıt tablosunda iki sorun daha görüldü:
- AC-2 iki koşulu tek kriterde birleştiriyor.
- AC-9 ve AC-18 için kanıt olarak yalnız kullanıcının "beklenen şekilde" demesi var. Ajan VM
  testini isterken hangi kanıtın geri getirileceğini söylememişti.

Ajanın sohbet mesajlarında da benzer bir sorun var. REST-341 için yazılan bir sınıflandırma
mesajında "Triyaj", "hangi şeritten gitmeli?", "Kural sırayla uygulanıyor", "tüketim işleyicisi
her iki tarafta `Preserve`" ve "CHANGE şeridi" ifadeleri geçti. Proje sahibi bu mesajla karar
veremedi. Sorunun kaynağı şu: ajan İngilizce süreç belgelerinin terimlerini sohbete kelime kelime
çevirerek taşıyor, kullanıcının görmediği metinlere adıyla atıf yapıyor, kod tanımlayıcılarını
açıklamadan kullanıyor.

## Decision
Ajan, spec, plan, ADR ve kullanıcıya yazdığı her mesajda `docs/conventions.md` "Writing rules"
bölümündeki kurallara uyar. Bölüm üç parçadan oluşur:
- Belgeler için beş kural (Y1–Y5).
- Kullanıcıyla iletişim için, mesaj türüne göre uygulanan dokuz kural (İ1–İ9).
- İngilizce süreç terimlerini sabit Türkçe karşılıklarına bağlayan bir sözlük.

Kurallar tek bir yerde durur. Şablonlar, prompt'lar, `workflows/segments.md` ve `AGENTS.md`
yalnızca o bölümü gösterir (ADR 0001).

Bu değişiklik için spec yazılmadı. Değişiklik yalnızca belge şablonlarına ve yazım kurallarına
dokunuyor, ürünün davranışı değişmiyor. Jira kaydı açılmadı; proje sahibinin onayıyla doğrudan
`DEV` dalına tek commit olarak gitti (`docs/decisions/0009`).

## Consequences
- Kazanç: Onay isteyen mesajlar öneriyle başlar ve kararı sonucuyla sorar. Proje sahibi
  süreç belgelerini okumadan karar verebilir.
- Kazanç: Kullanıcıdan istenen her testte geri getirilecek kanıt yazılı olur. Kullanıcı beyanı
  kanıt tablosunda ayrıca işaretlenir ve kriteri kanıtlamaz. Spec 0002'deki AC-9 durumu tekrarlanmaz.
- Kazanç: Kabul kriterleri tek koşullu olur. Bir koşulun kanıtı eksik kaldığında bu, öbür
  koşulun kanıtının arkasına gizlenmez.
- Bedel: **Hiçbir kural araçla zorlanmıyor.** `scripts/doctor` sohbeti göremez, belge yazımını da
  denetlemiyor. Uygulama, ajanın kuralları okumasına ve insanın onay noktasında kontrol etmesine bağlı.
- Bedel: Sözlük yeni süreç terimleri eklendikçe elle güncellenmeli. Sözlükte olmayan bir terim
  yine kelime kelime çevrilebilir.
- Bedel: Kural sayısı 14 ve bölüm yaklaşık 90 satır. `AGENTS.md` bölümü yalnızca bir satırla
  gösteriyor; ajan `docs/conventions.md` dosyasını okumazsa kuralları görmez.

## Alternatives considered
- **Ayrı bir `/ste` komutu:** Belgeyi istendiğinde denetleyen bir komut. Reddedildi. Komut
  çağrılmayı bekler, dolayısıyla unutulur. Kurallar zaten okunan şablonlara ve prompt'lara
  gömülünce ek adım gerekmeden uygulanıyor.
- **STE'yi olduğu gibi uygulamak, belgeleri İngilizceye çevirmek:** Reddedildi. `docs=tr`
  kararını bozar. Belgelerin tamamını yeniden yazmak gerekir.
- **Süreç belgelerini (`workflows/`, `prompts/`) Türkçeleştirmek:** Reddedildi. Bu dosyalar
  İngilizce protokol olarak sabit (`docs/conventions.md` → Language). Sorun belgelerin dilinde
  değil, ajanın o dili sohbete taşımasında. Sözlük ve İ8 bunu kaynağında çözüyor.
- **Claude Code "output style" ile zorlamak:** Reddedildi. Araca özgü bir özellik; kurallar başka
  bir araçta kaybolur (ADR 0001).
- **Cümle uzunluğu sınırı koymak:** Reddedildi. Denetimde 700 cümleden 4 isabet verdi.

## Revisit triggers
- Bu karardan sonraki 3 spec'ten birinde Y3'ün listesindeki bir kelime ("gerekirse", "uygun",
  "hızlı", "makul", "yeterli", "vb.") onay noktasına kadar düzeltilmeden gelirse: `scripts/doctor`'a bu kelimeleri arayan, yalnızca uyarı veren bir kontrol eklenir.
- Kanıt tablosunda bir kriter yine yalnızca "Kullanıcı beyanı" ile kapanırsa: İ2'nin
  `prompts/verify.md` dışındaki kullanıcı testlerine de taşınması gerekir.
- Proje sahibi bir mesajı süreç ya da kod adı yüzünden anlamazsa: ilgili terim sözlüğe eklenir.
- Saha runbook'ları (KUTU-REHBERI.md, REST-331 runbook) yeniden yazılırken: bu kurallar o
  belgelere ayrı bir kararla genişletilir.
