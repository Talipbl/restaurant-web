# ADR 0004 — ANEW çalışma sistemine geçiş ve ADR.md'nin tarihsel taban olması

- Status: Accepted
- Date: 2026-10-01

## Context
Proje kuralları üç dosyada kopya hâlinde yaşıyordu: 462 satırlık `CLAUDE.md`, onun Codex özeti olan
119 satırlık `AGENTS.md` ve `.github/copilot-instructions.md`. Mimari kararların tamamı tek bir
`ADR.md` dosyasındaydı (815 satır, yaklaşık 60 satırlık karar günlüğü). İşler Jira kaydından doğrudan
koda geçiyordu; yazılı spec, plan onayı kaydı, bağımsız inceleme adımı ve tek bir doğrulama komutu
yoktu. Test projeleri solution build'ine dahil olmadığı için 16 test bir aydır kırmızıydı ve bunu
hiçbir kapı yakalamıyordu.

## Decision
ANEW (AI Native Engineering Workspace) şablonu projeye aşamalı olarak uyarlanır ve projenin çalışma
sistemi olur. Kurallar tek kaynakta toplanır: `AGENTS.md` yön levhası, içerik `docs/` altında.
Uyarlama kararları:

1. Mod `lite`; sohbet ve doküman dili Türkçe, protokol alanları İngilizce.
2. `ADR.md` 2026-10-01 öncesinin tarihsel tabanı olarak yerinde kalır ve bölünmez; karar günlüğüne
   yeni satır eklenmez. Yeni kararlar `docs/decisions/` altında tek tek dosyalanır. Şablonun
   0001–0003 kayıtları süreç kararı olarak geçerlidir.
3. Dal adı Jira anahtarıdır (şablonun `feature/<spec-no>-<ad>` biçimi uygulanmaz); spec dosyasında
   dal adı geçmez, mini-spec'in `Source:` alanı iş kaydını taşır.
4. Commit'ler plan adımı boyutundadır ve ajan tarafından hazırlanır (şablonun varsayılanı); eski
   "yalnız açıkça istenince commit" kuralı kalkar. Birleştirme merge commit ile yapılır.
5. Tuzak listesi `docs/pitfalls.md`'ye alana göre gruplanarak, içeriği değiştirilmeden taşınır.
6. "Test pratik değilse build ve kod incelemesi yeter" esnekliği kalkar: her kabul kriteri bir teste
   ya da tekrarlanabilir gözleme bağlanır.
7. Kırmızı testler düzeltilir; CI kapısı ondan sonra zorunlu olur. Test kapatılmaz.

## Consequences
- Kazanç: niyet, plan onayı ve kanıt dosyalarda kalır; inceleme üretenden bağımsızdır; insan, ajan
  ve CI aynı `scripts/check` komutunu çalıştırır; kurallar tek yerde durur.
- Bedel: her iş için spec ve plan yazma maliyeti; `scripts/check` bugünkü haliyle yaklaşık 11
  dakika sürer; tuzak listesi artık her oturumda otomatik yüklenmez, ilgili bölümün okunması
  `AGENTS.md`'deki işaretçiye bağlıdır.
- İki karar kaynağı vardır (tarihsel `ADR.md` ve `docs/decisions/`); `ADR.md`'deki bir kararı
  değiştiren yeni ADR, eskisine başlık adıyla atıf yapar.

## Alternatives considered
- **`ADR.md`'yi karar başına dosyalara bölmek:** reddedildi — yaklaşık 60 kararın elle bölünmesi
  hata riski taşır, bağlamı (kararlar birbirine atıf yapar) koparır ve yeni bilgi üretmez.
- **Şablonu olduğu gibi kopyalamak:** reddedildi — `scripts/init` mevcut `CLAUDE.md`'yi ezer,
  `.gitignore`'daki `docs` satırı kuralları sessizce depo dışında bırakırdı ve projenin yaşanmış
  sorunlara dayanan kuralları (Jira dalı, `git stash` yasağı, tuzak listesi) kaybolurdu.
- **Mevcut düzeni sürdürmek:** reddedildi — kural kopyaları ayrışıyordu ve "bitti" iddiasını
  zorlayan bir kapı yoktu.

## Revisit triggers
- Ekip tek geliştiriciden büyürse: `strict` moda geçiş ve önemsiz değişiklik politikası.
- `scripts/check` süresi çalışma döngüsünü fiilen yavaşlatırsa.
- Tuzak listesinin okunmadığı için tekrarlanan bir hata görülürse: işaretçi yerine otomatik yükleme.
