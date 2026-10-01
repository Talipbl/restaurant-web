# ADR 0006 — ANEW geçişinin kapanışı

- Status: Accepted
- Date: 2026-10-01

## Context
ADR 0004 ile başlayan ANEW geçişi yedi fazlık bir yol haritasıyla (`ANEW-YOL-HARITASI.md`) yürütüldü.
Yol haritası geçici bir dosyaydı; bu kayıt onun kapanış özetidir ve dosyanın yerine geçer. ADR 0004
kabul edildiği için düzenlenmedi; ondan sapmalar burada yazılıdır.

## Decision
Geçiş tamamlanmış sayılır ve yol haritası dosyası silinir. Projenin çalışma sistemi artık depodaki
şu parçalardır:

| Parça | Yer |
|---|---|
| Yön levhası ve sekiz değişmez kural | `AGENTS.md` (40 satır); `CLAUDE.md` ve `.github/copilot-instructions.md` ona işaret eder |
| Kurallar | `docs/` — architecture, domain, conventions, testing, security, git, pitfalls (63 + 1 tuzak) |
| Kararlar | `ADR.md` (2026-09-27'ye kadarki tarihsel taban) ve `docs/decisions/` (0001–0003 süreç, 0004 geçiş, 0005 kontrol sözleşmesi, bu kayıt) |
| Süreç | `workflows/`, `prompts/`, `docs/roles/`; iş kayıtları `specs/active/` → `specs/done/`, planlar `specs/plans/` |
| Doğrulama | `scripts/check` (bulut ve kutu derlemesi, ~45 sn), `scripts/test` (11 test projesi, ~10 dk), `scripts/doctor` (yapı ve spec/plan kapıları) |
| CI | `check.yml`: PR'da `doctor --strict` ve `scripts/check`; `tests.yml`: `development`'a birleştirmeden sonra `scripts/test` |
| Claude Code | `.claude/` — 12 komut, salt okunur `reviewer` alt ajanı, `specs/done/` koruma hook'u, izin yasakları (`git stash` dâhil) |

Geçiş sırasında ayrıca: bir aydır kırmızı olan 16 test çözüldü (ikisi gerçek kod hatasıydı: gün sonu
raporu ve kullanıcı adı çözümü; kalanı eskimiş beklenti ve şablon artığı), ve pilot iş olarak
REST-332 (davet linki kotası, `specs/done/0001-davet-linki-kotasi.md`) sürecin tamamından geçirildi.

## Consequences
ADR 0004'ten sapmalar:

- **Kontrol sözleşmesi daraldı** (ADR 0005): `scripts/check` testleri çalıştırmaz. 0004'ün "her kriter
  teste ya da gözleme bağlanır" kararı geçerlidir, ama kırmızı testi birleştirmeden önce yakalayan
  otomatik bir kapı yoktur.
- **Entegrasyon dalı `development`'tır**, `master` değil; 0004 yazılırken eski kuraldan `master` diye
  taşınmıştı. `docs/git.md` ve `check.yml` düzeltildi.
- **Commit biçiminde Jira anahtarı yoktur**: `type(scope): Türkçe özet [plan NNNN/k]`.

Pilotun gösterdikleri (ölçümler `specs/done/0001-davet-linki-kotasi.md` skor kartında):

- Bağımsız inceleme ve doğrulama, işi yapanın gözden kaçırdığı şeyleri yakaladı: iki yanlış doküman
  cümlesi, bir yanıltıcı test yorumu, vekil sunucu arkasında ortak kota sayacı riski ve işin kapsamı
  dışında beş açık.
- Bedeli: küçük bir düzeltme için iki inceleme, bir doğrulama ve dört tam kontrol koşusu; bu maliyet
  ADR 0005'e yol açtı.

Geçiş kapanırken açık kalanlar (bu kayıt bir iş listesi değildir; sahipleri ve izlendikleri yer yazılıdır):

| İş | Sahip / izlendiği yer |
|---|---|
| REST-332 canlıya alınmadan önce `App:KnownProxies` gözlemi | Talip — REST-332 iş kaydı, spec 0001 "Ship condition" |
| İş API kotasının önek listesi gerçek rotaları kaçırıyor | REST-333 |
| Ayrıştırılamayan `KnownProxies` girişi bütün forwarded başlıklara güven açıyor | REST-334 |
| 429 yanıtı gövdesiz ve `Retry-After`'sız | REST-335 |
| Kota bağlantısı ve davet rotası için sözleşme testi | REST-336 |
| Paket güvenlik açığı uyarıları (Scriban kritik) | REST-337 |
| `development` için dal koruması (`doctor` ve `check` zorunlu); varsayılan dalın `development` yapılması | Talip — GitHub depo ayarı. Yapılana kadar `tests.yml`'in elle tetiklemesi görünmeyebilir |
| CI iş akışlarının ilk koşularının sonucu | Talip — GitHub Actions; çağırdıkları betikler yerelde denendi, iş akışlarının kendisi CI'da doğrulanmadı |
| `restaurant-web-ui` için aynı sistem | Ayrı karar; bu deponun `docs/` içeriği kopyalanmaz, şablondan yeniden bootstrap edilir |

## Alternatives considered
- **Yol haritasını depoda tutmak:** reddedildi — fazlar bitti; kalıcı bilgi `docs/` ve `docs/decisions/`
  altındadır, açık işler Jira'dadır. İkinci bir durum kaydı zamanla bayatlar.
- **Kapanışı ADR 0004'e eklemek:** reddedildi — kabul edilmiş kararlar düzenlenmez
  (`docs/decisions/README.md`).

## Revisit triggers
- ADR 0005'in tetikleyicileri (kırmızı testin birleştirme sonrası tekrar tekrar görülmesi).
- Sürecin maliyeti küçük işlerde fiilen atlanmasına yol açarsa: önemsiz değişiklik politikası
  (`docs/git.md`) ve mod (`lite`) yeniden değerlendirilir.
- Ekip tek geliştiriciden büyürse: `strict` mod.
