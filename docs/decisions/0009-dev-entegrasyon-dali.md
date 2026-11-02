# ADR 0009 — Entegrasyon dalı `DEV`; belge ve süreç işi onayla doğrudan `DEV`'e

- Status: Accepted
- Date: 2026-10-06

## Context
`docs/git.md` ve ADR 0006 entegrasyon dalını `development` olarak tanımlıyor. `development`'a
doğrudan commit yasak ve her iş, Jira anahtarıyla adlandırılmış bir dalda yürüyor.

ADR 0008'deki yazım kuralları değişikliği ürün davranışına dokunmuyordu. Proje sahibi bu iş için
Jira kaydı açılmasını istemedi ve commit'in doğrudan `DEV` dalına atılmasını istedi. `DEV`, o
tarihte `development` ile aynı commit'ten (`ed92429`) ayrılmış bir daldı ve kurallarda geçmiyordu.
Bu commit, yazılı kuralla uyuşmayan bir durum yarattı.

Belge ve süreç işleri (şablon, prompt, yazım kuralı, ADR) küçük ve sık. Her biri için Jira kaydı,
dal ve PR açmak, işin kendisinden uzun sürüyor. Ekip fiilen tek geliştirici.

## Decision
Proje sahibi entegrasyon dalını `development`'tan `DEV`'e taşır. İş dalları `DEV`'den açılır ve PR'lar
`DEV`'e açılır.

Ürün davranışını değiştirmeyen belge ve süreç işini ajan, kullanıcının o commit için sohbette verdiği
açık onayla doğrudan `DEV`'e commit eder. Kapsam ve koşullar `docs/git.md` → Branching'dedir. Kod,
test, migration ve yapılandırma değişikliği bu istisnaya girmez.

Bu karar şu ifadelerin yerine geçer: ADR 0006'daki "Entegrasyon dalı `development`'tır" ve ADR 0005,
0006, 0007'de entegrasyon dalı anlamında geçen her `development`. O ADR'lerin geri kalanı geçerlidir.

## Consequences
- Kazanç: Belge ve süreç işi tek commit'le biter. Yazım kuralı ya da şablon düzeltmesi için Jira,
  dal ve PR gerekmez.
- Kazanç: Yazılı kural ile fiilî uygulama yeniden uyuşur.
- Bedel: Doğrudan commit edilen işi bağımsız bir inceleme görmez. `docs/git.md` → Trivial changes
  politikasındaki "PR + bağımsız inceleme" adımı bu işlerde yok. Bir şablon hatası, sonraki spec ya da
  plan yazılana kadar fark edilmeyebilir.
- Bedel: `development` dalı uzak sunucuda duruyor. `DEV` ile `development` ayrışırsa bir PR yanlış dala
  açılabilir. GitHub'daki açık PR'ların hedefi ve varsayılan dal ayarı proje sahibinin elle yapacağı işler.
- Bedel: Kabul edilmiş ADR'ler değiştirilmediği için 0005–0007 hâlâ `development` diyor. Okur bu
  ADR'ye bakmazsa yanlış dalı görür.

## Alternatives considered
- **`DEV` çalışma dalı olsun, `development`'a PR ile gitsin:** Entegrasyon dalı değişmezdi, ADR'lere
  dokunulmazdı. Proje sahibi `DEV`'in `development`'ın yerine geçmesini seçti.
- **Kod dahil her iş onayla `DEV`'e gidebilsin:** Reddedildi. AGENTS.md'deki "No spec, no code" ve
  "Plan before build" kuralları kod işlerinde atlanabilir hale gelirdi.
- **Belge işleri için de Jira dalı ve PR şartı sürsün:** Reddedildi. Tek geliştiricili ekipte belge
  düzeltmesinin maliyetini işin kendisinden büyük yapıyor.

## Revisit triggers
- Doğrudan commit edilen bir belge değişikliği bir spec, plan ya da onay noktasını bozarsa ve bu ancak
  sonraki işte fark edilirse.
- Ekip tek geliştiriciden büyürse.
- Bir PR yanlışlıkla `development`'a açılırsa: `development` dalı silinir ya da korumaya alınır.
