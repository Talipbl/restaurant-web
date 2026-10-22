# Orkestrasyon — aşamaları alt ajanlara dağıtmak

Lite modda `/new-feature` aşamaları kendisi çalıştırmaz: her aşamayı işin riskine ve kapsamına göre
seçilmiş bir alt ajana verir, onay noktalarını kullanıcıya taşır, devri dosyalarla yapar.

Maliyetin büyük kısmı bağlamın boyundan gelir, modelden değil (`docs/decisions/0014`). Bu yüzden
kural şudur: **her ajan yalnız brief'te adı geçen dosyaları okur ve hiçbir dosya iş boyunca birikmez.**

## Akış

```
ANALİZ + PLAN → [onay: spec + plan] → GELİŞTİRME (dilimler) → DOĞRULAMA → [onay: teslim] → TESLİM
```

| Aşama | Ajan | Model / effort | Çıktı | Kullanıcı |
|---|---|---|---|---|
| **1. Analiz + plan** | `analyst` | Opus / high | spec (`Status: Approved` onayda) + plan | netleştirme soruları; **tek onay: spec + plan** |
| **2. Geliştirme** | `developer`, dilim başına yeni ajan | matris, en fazla Opus / high | kod + testler, `NNNN-devir.md` | yalnız sapma sorusu |
| **3. Doğrulama** | `qa` | matris, en fazla Opus / high | `NNNN-verify.md` | açık varsa karar |
| **4. Teslim** | orkestratör | Sonnet / high | tek commit: kod + spec `specs/done/` | **teslim onayı** |

- **Tek onay noktası, iki sonuç:** kullanıcı spec'i ve planı birlikte onaylar. Onay gelince ajan
  spec'e `Status: Approved`, plana `Approved by / on: <ad>, <YYYY-MM-DD>` yazar ve orkestratör
  geliştirmeyi hemen başlatır. Ayrı bir "geliştirmeye geç" onayı sorulmaz.
- **Geliştirmede commit atılmaz.** Bütün dilimler ve doğrulama bitene kadar değişiklik çalışma
  ağacında kalır.
- **Ayrı inceleme ve triyaj aşaması yoktur.** Bağımsız denetimi doğrulama ajanı yapar: üreten
  ajanın sohbetini değil, spec'i, planı ve çalışma ağacını görür (AGENTS.md kural 3).
- **Doğrulama açığı** (kanıtı olmayan kriter, kırmızı test) yeni bir `developer` dilimine verilir;
  ardından doğrulama yalnız o açıklar için yeniden çalışır. Üç turdan sonra açık kalırsa R-06.
- Elle inceleme isteyen kullanıcı `/review` komutunu ayrıca çalıştırabilir; akışın parçası değildir.

## Orkestratör

- Ana oturumdur; **her iş için yeni oturum** açılır, başlık `<JIRA> · ORKESTRA`.
- Kod, spec ya da plan içeriği yazmaz.
- Her aşama için brief hazırlar, alt ajanı başlatır, sonucu dosyadan denetler.
- Giriş kontrolleri atlanmaz. `specs/active/` altında aynı işin spec'i varsa durumunu ve planın onay
  satırını bildirir, sıradaki aşamadan devam eder; ikinci spec açmaz.
- İki onay noktasında durur: spec + plan onayı ve teslim. Yalnız açık onayla sürer.
- Geniş bir ön keşif gerekirse yerleşik `Explore` ajanını Haiku ile kullanabilir.

## İş dosyaları

Bir işin dosyaları `specs/plans/` altında ayrıdır; her biri tek bir amaca hizmet eder:

| Dosya | Yazan | İçerik | Boy sınırı |
|---|---|---|---|
| `NNNN-plan.md` | analyst | dosyalar, adımlar, açık riskler, kriter ↔ kanıt eşlemesi, onay satırı | ~25 KB |
| `NNNN-devir.md` | developer | son dilimin devir notu — **her dilim üzerine yazar** | ~30 satır |
| `NNNN-verify.md` | qa | kriter ↔ kanıt tablosu, açıklar | — |

- **Onaylı sapma** planın kendisine işlenir: adım ya da dosya listesi güncellenir, "Build sapmaları
  (onaylı)" listesine tek satır eklenir (`S-n — <ne değişti> — <kim, tarih>`).
- Devir notu birikmez. Not yalnız sıradaki ajanın bilmesi gerekeni taşır: durum, son test sonucu,
  yarım iş, bilinen kırık testler, bekleyen bulgular, **bu işin ilgili test sınıfları ve `./scripts/test` komutları**.
- Repo dışına not yazılmaz.

## Model ve effort seçimi

Hiçbir aşama Opus / high'ın üstüne çıkmaz (`xhigh` ve `max` kullanılmaz). Orkestratör seçtiği
hücreyi brief'e gerekçesiyle yazar.

**Geliştirme dilimi ve doğrulama:**

| | Kapsam küçük | Kapsam büyük |
|---|---|---|
| **Risk yok** | Sonnet / high | Opus / medium |
| **Risk var** | Opus / medium | Opus / high |

- **Risk var:** spec'in risk tablosunda en az bir "Evet" — kiracı/şube izolasyonu, senkron/replikasyon,
  EF migration, auth/CSRF, kutunun çevrimdışı çalışması. Tablo yoksa risk var sayılır.
- **Kapsam küçük:** dilim yalnız belgeye, teste, araca ya da yoruma dokunur, ya da en fazla 3 üretim
  dosyasına dokunur. Dosyalar plandaki adım tanımından okunur.
- Sonnet yalnız `high` ile kullanılır.
- **Yükseltme:** Sonnet ajanı aynı kırmızı testte iki kez takılırsa ya da bir sapma isterse orkestratör
  o dilimi Opus / medium ile yeni bir alt ajanda yeniden başlatır ve bunu kaydeder.

## Brief

Her alt ajan sohbet özeti değil, şunları alır:

- okunacak dosyaların tam listesi: spec, plan, `NNNN-devir.md`, doğrulama açığı düzeltiliyorsa
  `NNNN-verify.md`, ve `docs/pitfalls.md`'nin dokunulan alana ait bölüm adları,
- kapsam ve durma noktası (hangi adımlar, nerede durulacağı),
- seçilen model, effort ve matristeki hücre,
- dal kuralı: `git status --short --branch` ile başla; commit atma, dal değiştirme, `git stash` kullanma.

Brief'te olmayan iş dosyası okunmaz.

## KAPI protokolü

Alt ajan kullanıcıyla konuşamaz. Onay noktasına, bir sapmaya ya da bir netleştirme sorusuna gelince
durur ve son mesajını şu blokla bitirir:

```
KAPI: <spec + plan onayı | sapma | soru>
Soru: <tek karar>
Öneri: <önerisi ve gerekçesi>
Ayrıntı: <dosya:bölüm>
```

Orkestratör soruyu kullanıcıya sorar; cevabı kullanıcının sözüyle aynen aynı ajana iletir
(`SendMessage`), ajan bağlamını koruyarak sürer. **Hiçbir sapma sorulmadan uygulanmaz.** Uzun içerik
önce ilgili iş dosyasına yazılır; KAPI bloğu yalnız onu gösterir.

## Dönüş biçimi

Alt ajanın son mesajı en fazla ~15 satırdır: durum, kanıt (komut ve geçen/toplam), değişen dosyalar,
yazdığı iş dosyası ve varsa KAPI bloğu.

## Dilimleme

- Geliştirme her alt ajanda en fazla 2–3 plan adımı alır. Dilim bitince ajan `NNNN-devir.md`'yi yeniden yazar.
- Kapsam dışı yeni bulgu işe eklenmez; devir notunda "bekleyen bulgu" olur, teslimde bekleyen
  listeye yazılır.

## Ayrı oturum

Kullanıcının uzun süre elle katılması gereken işler (gerçek veritabanında ölçüm, kutu kurulumu gibi)
alt ajanda değil ayrı oturumda yürür; devir yine iş dosyalarıyla olur.

## Teslim

Orkestratör teslim onayını ister. Onay mesajında şunlar olur: kriter ↔ kanıt tablosunun özeti,
değişen dosyalar, bekleyen bulgular ve commit mesajı taslağı. Teslim onayı bu commit'in iznidir.
Onay gelince orkestratör:

1. İşte bir öğrenme tetikleyicisi yaşandıysa kaydı yazar (`docs/conventions.md` "Öğrenme turu");
   yaşanmadıysa bu adımı atlar.
2. EF migration ya da kutu güncellemesi varsa `engineering:deploy-checklist` skill'ini çalıştırır.
3. Spec'te DoD maddelerini işaretler, `Status: Shipped` yazar ve dosyayı `specs/done/` klasörüne taşır.
4. Kodu, testleri, iş dosyalarını ve taşınan spec'i **tek commit** olarak atar (`docs/git.md` "Commits").
5. Oturumun maliyetini çıkarır (`python -I ~/.claude/scripts/session_cost.py <transcript klasörü> <JIRA>`).

Push ve PR yalnız kullanıcı isteyince yapılır.
