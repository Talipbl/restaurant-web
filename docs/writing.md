# Yazım kuralları (ASD-STE100'den uyarlanmış)

> Kapsam: spec, plan, ADR ve ajanın kullanıcıyla yazışması. Kod yorumlarının kuralları
> `docs/conventions.md` "Kod yorumları" bölümündedir. Saha runbook'ları
> kapsam dışıdır. Bu kurallar STE uyumluluğu iddia etmez; STE yalnız İngilizce için tanımlıdır.
> Araç zorlamaz: Analyst spec'i yazdıktan sonraki öz-eleştiride kontrol eder, insan onay noktasında
> kontrol eder; kod yorumlarını inceleme kontrol eder. Gerekçe: `docs/decisions/0008`.

## Belgeler: spec, plan, ADR

- **Y1 — Her terimin tek anlamı olur.** Terimi `docs/domain.md`'deki adıyla yazın. Yeni bir
  terimi ilk geçtiği yerde tanımlayın. Aynı kelimeyi iki ayrı şey için kullanmayın.
  - Yanlış: Bir satırda "işareti elle silme", alt satırda "işareti sil" (iki ayrı dosya).
  - Doğru: `state/update-maintenance.json` dosyasını silmeyin. / `identity/reprovision-required` dosyasını silin.
- **Y2 — Her kabul kriteri tek bir davranışı anlatır.** Ayrı testlerle sınanan koşulları ayrı
  kriterlere bölün. Aynı testle kanıtlanan koşullar aynı kriterde kalabilir. Spec en fazla 15
  kabul kriteri taşır; daha fazlası işin iki spec'e bölünmesi gerektiğini gösterir.
  - Yanlış: "Yer tutucu kaldığında hazırlama durur ve kutu kendini yeniden kaydeder." (iki davranış)
  - Doğru: AC-2 yer tutucu ya da yanlış anahtar yolu kaldığında hazırlama durur (tek test, iki veri satırı).
- **Y3 — Ölçülemeyen nitelik ve koşul kullanılmaz.** "gerekirse", "uygun", "hızlı", "makul",
  "yeterli", "vb." yerine bir sayı ya da somut bir koşul yazın.
  - Yanlış: "Doğrulama yerelde yapılır: `scripts/check` ve gerekirse `scripts/test`."
  - Doğru: "… `scripts/test` de çalıştırılır, şu koşulda: <somut, sınanabilir koşul>."
- **Y4 — Her eylemin nesnesi ve yeri belli olur.** Plan adımında dosyanın yolunu ya da komutu
  yazın. "Kontrol et" ve "düzelt" tek başına kullanılmaz.
  - Yanlış: "Servisi durdur, eski token'ı sil."
  - Doğru: "`Restaurant BranchBox` servisini durdurun. `identity\enrollment-token.txt` dosyasını silin."
- **Y5 — Önce öneri, sonra gerekçe.** Her soru, risk ve bulgu `Öneri:` satırıyla başlar. ADR'nin
  karar cümlesi etken çatıda yazılır ve kimin ne yaptığını söyler.

## Kullanıcıyla iletişim

Kurallar mesajın türüne göre uygulanır:

| Mesaj türü | Örnek | Kurallar |
|---|---|---|
| Karar veya onay isteği | spec onayı, plan onayı, seçenek tercihi | İ1, İ6–İ9 |
| Kullanıcıya iş verme | "VM'de şunu çalıştırın" | İ2, İ4, İ6–İ8 |
| Durum ve sonuç raporu | "bitti", test sonucu, devir notu | İ3, İ4, İ6–İ8 |
| Açıklama ve öğretme | "X nedir?", mimari anlatım | Yalnız İ4 ve İ8 |

- **İ1 — Karar isteği.** Öneriyi en başa yazın, gerekçeyi sonra. Her madde tek bir karar sorar.
  Seçenekleri numaralayın. Mesajın sonunda, onay gelirse ne olacağını tek cümleyle yazın.
- **İ2 — Kullanıcıya iş verme.** Her adım tek bir eylemdir ve şunları söyler: tam komut, nerede
  çalışacağı (makine, kabuk), beklenen sonuç ve **geri getirilecek kanıt** (log yolu, çıktı
  satırı, ekran görüntüsü). Kullanıcının "oldu" demesi kanıt değildir. Kanıt tablosunda
  "Kullanıcı beyanı" olarak ayrıca yazılır ve o kriter kanıtlanmış sayılmaz.
- **İ3 — Durum raporu.** Her iddia üç etiketten birini alır: **Doğrulandı** (kanıtıyla),
  **Doğrulanmadı**, **Varsayım**. "Büyük ölçüde", "muhtemelen çalışır", "sorun olmamalı" kullanılmaz.
- **İ4 — Terimler.** Sohbette belgedeki terimi kullanın. Dosya ve servis adlarını tam yazın:
  "servis" değil, `Restaurant BranchBox` servisi.
- **İ5 — Kullanıcının talimatı belirsizse.** Eylemin geri alınması zorsa önce tek satırla
  teyit isteyin: "Anladığım: …". Eylem kolayca geri alınabiliyorsa varsayımınızı yazın ve devam edin.
- **İ6 — Okurun görmediği metne adıyla atıf yapılmaz.** Süreç kavramını adıyla değil, ne
  yaptığıyla anlatın. Kaynak gerekiyorsa bağlantısını verin.
  - Yanlış: "Kural sırayla uygulanıyor."
  - Doğru: "Bu işi sınıflandırmak için süreçteki üç soruyu sırayla sordum (`workflows/change-request.md`)."
- **İ7 — Kod tanımlayıcısı açıklamasız kullanılmaz.** Önce davranışı iş diliyle anlatın.
  Tanımlayıcıyı ve dosya bağlantısını ondan sonra, kanıt olarak verin.
  - Yanlış: "Tüketim işleyicisi her iki tarafta `Preserve`."
  - Doğru: "Satıştan stok düşen işlem hem kutuda çalışır hem de satış buluta aktarılınca bulutta
    yeniden çalışır (`ReplayBehavior.Preserve`)."
- **İ8 — Kelime kelime çeviri yapılmaz.** İngilizce süreç terimi için aşağıdaki sözlükteki
  karşılığı kullanın. Sözlükte yoksa terimi çevirmeyin, anlamını bir Türkçe cümleyle anlatın.
  - Yanlış: "şerit" (lane), "triyaj" (triage).
- **İ9 — Kararı sonucuyla sorun, sınıf adıyla değil.** Her seçeneğin maliyetini yazın: süre,
  gereken onaylar, gereken kanıtlar.
  - Yanlış: "Hangi şeritten gitmeli? Önerim: CHANGE şeridi."
  - Doğru: "Önce kısa bir spec yazalım mı? Önerim: Evet, çünkü …"

## Süreç terimleri sözlüğü

Sohbette ve Türkçe belgelerde İngilizce süreç terimi yerine bu karşılıkları kullanın. Şablon
başlıkları, alan adları ve `Status:` değerleri İngilizce kalır (yukarıdaki Language bölümü).

| İngilizce (süreç belgelerinde) | Türkçe karşılığı |
|---|---|
| triage | işi sınıflandırma |
| lane: BUG / TRIVIAL / CHANGE | Ad kullanılmaz; sonucu yazılır: "önce hatayı gösteren test, sonra düzeltme" / "spec'siz tek commit" / "kısa spec ve plan" |
| segment | aşama (analiz, plan, geliştirme, inceleme, doğrulama) |
| gate | onay noktası |
| handoff | devir notu |
| entry check | giriş kontrolü |
| acceptance criterion (AC) | kabul kriteri |
| changed behavior (CB) | değişen davranış |
| preserved behavior (PB) | korunan davranış |
| characterization | bugünkü davranışın kaydı |
| blast radius | etki alanı (değişecek dosyalar) |
| plan drift | plandan sapma |
| recovery ramp (R-xx) | kurtarma yolu; numarayla birlikte ne yaptığını yazın |
| finding: real / noise / investigate | bulgu: gerçek / gürültü / araştırılacak |
| ship | teslim (spec `specs/done/` klasörüne taşınır) |
