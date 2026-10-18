# Orkestrasyon — segmentleri alt ajanlara dağıtmak

Lite modda `/new-feature` segmentleri kendisi çalıştırmaz: her segmenti işin riskine ve kapsamına
göre seçilmiş bir alt ajana verir, onay kapılarını kullanıcıya taşır, devri plan dosyasıyla yapar.
Segmentlerin sözleşmesi (`segments.md`) değişmez; değişen yalnız segmenti kimin, hangi modelle
çalıştırdığıdır.

Bu düzenin gerekçesi maliyet değil: onay kapıları, bağımsız doğrulama (AGENTS.md kural 3) ve her
segmentin küçük bir bağlamla çalışması. Birbirine bağlı adımlardan oluşan işte alt ajanlara bölmek
tek başına para kazandırmaz; tasarruf aşağıdaki matristeki effort ve model seçiminden gelir.

## Orkestratör

- Ana oturumdur; **her iş için yeni oturum** açılır, başlık `<JIRA> · ORKESTRA`.
- Kod, spec ya da plan içeriği yazmaz. Plana yalnız kapı kayıtlarını yazar: inceleme raporunu
  olduğu gibi ve kullanıcının triyaj kararlarını.
- Her segment için brief hazırlar, alt ajanı başlatır, sonucu dosyadan denetler, sonraki segmente
  geçmek için kullanıcının onayını bekler.
- Geniş bir ön keşif gerekirse yerleşik `Explore` ajanını Haiku ile kullanabilir.

## Alt ajanlar

| Ajan | Segment | Varsayılan | Rol belgesi |
|---|---|---|---|
| `analyst` | ANALYZE | Opus / high | `docs/roles/analyst.md` |
| `developer` | PLAN, BUILD dilimi, FIX | Opus / medium | `docs/roles/developer.md` |
| `reviewer` | REVIEW | Opus / xhigh | `docs/roles/reviewer.md` |
| `qa` | VERIFY | Opus / medium | `docs/roles/qa.md` |

Tanımlar `.claude/agents/` altındadır. Segment ajanları geniş kod taramalarını `Explore` ajanına
Haiku ile verebilir; dar aramayı kendileri yapar.

## Model ve effort seçimi

Orkestratör modeli ve effort'u çağrıda yalnız bu bölüme göre değiştirir; kendi yargısıyla değiştirmez.
Seçtiği hücreyi brief'e gerekçesiyle yazar.

**BUILD dilimi, FIX ve VERIFY:**

| | Kapsam küçük | Kapsam büyük |
|---|---|---|
| **Risk yok** | Sonnet / high | Opus / medium |
| **Risk var** | Opus / medium | Opus / high |

- **Risk var:** spec'in risk tablosunda en az bir "Evet" — kiracı/şube izolasyonu, senkron/replikasyon,
  EF migration, auth/CSRF, kutunun çevrimdışı çalışması. Tabloyu ANALYZE doldurur, kullanıcı spec
  onayında görür. Tablo yoksa risk var sayılır.
- **Kapsam küçük:** dilim yalnız belgeye, teste, araca ya da yoruma dokunur, ya da en fazla 3 üretim
  dosyasına dokunur. Dosyalar plandaki adım tanımından okunur.

**Sabit roller:** ANALYZE Opus / high · PLAN Opus / high · REVIEW Opus / xhigh, risk varsa max ·
orkestratörün çevre işleri (commit/PR metni, Jira yorumu) Sonnet / high.

**Sınırlar:** Sonnet yalnız `high` ile kullanılır; `medium` agentik kodlamada belirgin kalite kaybı
verir, `xhigh` ve `max` için ölçülmüş bir kazanç yok. REVIEW'da Sonnet kullanılmaz.

**Yükseltme:** Sonnet ajanı aynı kırmızı testte iki kez takılırsa ya da bir sapma isterse orkestratör
o dilimi Opus / medium ile yeni bir alt ajanda yeniden başlatır ve bunu kaydeder.

## Brief

Her alt ajan sohbet özeti değil, şunları alır:

- girdi dosyalarının yolları (spec, plan, ilgili devir bölümleri, çalışma ağacı),
- kapsam ve durma noktası (hangi adımlar, nerede durulacağı),
- seçilen model, effort ve matristeki hücre,
- dal kuralı: `git status --short --branch` ile başla; commit atma, dal değiştirme, `git stash` kullanma.

## KAPI protokolü

Alt ajan kullanıcıyla konuşamaz. Spec onayına, plan onayına, bir sapmaya, bir netleştirme sorusuna
ya da triyaja gelince durur ve son mesajını şu blokla bitirir:

```
KAPI: <spec onayı | plan onayı | sapma | soru | triyaj>
Soru: <tek karar>
Öneri: <önerisi ve gerekçesi>
Ayrıntı: <dosya:bölüm>
```

Orkestratör soruyu kullanıcıya sorar; cevabı kullanıcının sözüyle aynen aynı ajana iletir
(`SendMessage`), ajan bağlamını koruyarak sürer. **Hiçbir sapma sorulmadan uygulanmaz.** Uzun içerik
(sapma listesi, rapor, tablo) önce plana yazılır; KAPI bloğu yalnız onu gösterir.

## Dönüş biçimi

Alt ajanın son mesajı en fazla ~15 satırdır: durum, kanıt (komut ve geçen/toplam), değişen dosyalar,
plana eklenen bölümün adı ve varsa KAPI bloğu.

## Dilimleme ve devir

- BUILD her alt ajanda en fazla 2–3 plan adımı alır. Dilim bitince ajan plana **"N. adıma devir"**
  yazar: durum, test sonuçları, yarım kalan iş, bilinen kırık testler, bekleyen bulgular.
- Devir yalnız plan dosyasıyla olur. Bölümler: "Build sapmaları (onaylı)", "N. adıma devir",
  "İnceleme N raporu", "İnceleme triyajı", "Düzeltme turu", "## VERIFY". Repo dışına not yazılmaz.
- Kapsam dışı yeni bulgu işe eklenmez; devir notunda "bekleyen bulgu" olur, SHIP'te bekleyen listeye
  yazılır.

## İnceleme ve düzeltme

- Orkestratör `reviewer`'ı doğrudan çağırır; inşa eden ajanın çıktısını değil diff'i ve spec'i verir.
- Raporu plana "İnceleme N raporu" olarak olduğu gibi yazar; kullanıcıya özetini ve bağlantısını getirir.
- Triyaj kararlarını plana "İnceleme triyajı" olarak yazar. "Bu işte" maddeleri yeni bir `developer`
  ajanına (FIX, matrise göre) verilir; düzeltme diff'i yine `reviewer`'a gider.

## Ayrı oturum

Kullanıcının uzun süre elle katılması gereken işler (gerçek veritabanında ölçüm, kutu kurulumu gibi)
alt ajanda değil ayrı oturumda yürür; devir yine plan dosyasıyla olur.

## Kapanış

İş bitince orkestratör:

1. Oturumun maliyetini çıkarır (`python -I ~/.claude/scripts/session_cost.py <transcript klasörü> <JIRA>`);
   alt ajan maliyeti oturum toplamına dahildir.
2. Kaç yükseltme olduğunu ve inceleme bulgularının hangi matris hücresinden çıktığını kaydeder.
3. Öğrenilenleri kaydeder.
4. Commit ve PR'ı yalnız kullanıcı isteyince yapar.
