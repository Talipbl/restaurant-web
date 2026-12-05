# Git

## Branching
- Dal adı **Jira anahtarıdır**: `REST-340`, `FED-160`. Entegrasyon dalı `DEV`'dir: iş dalları
  ondan açılır ve PR'lar ona açılır (`docs/decisions/0009`). `development` artık kullanılmaz.
  (`master` GitHub'da varsayılan dal olarak durur ama güncel değildir.)
- **Belge ve süreç işi `DEV`'e doğrudan commit edilebilir**, şu iki koşulun ikisi de sağlanırsa:
  1. Değişiklik ürün davranışını değiştirmez. Yalnız şunlara dokunur: `docs/`, `workflows/`,
     `prompts/`, `specs/` ve `specs/plans/` altındaki şablonlar, `AGENTS.md`, `CLAUDE.md`, `.claude/commands/`, `.claude/agents/`
     ya da kod dosyalarındaki yorumlar. Kod dosyasında değişen her satır bir yorum satırı ya da boş
     satırdır ve `scripts/check` yeşildir.
  2. Kullanıcı bu commit'i sohbette açıkça onaylar. Onay o commit içindir, sonrakilere geçmez.

  Bu işte Jira kaydı, iş dalı ve PR gerekmez. Yorum düzenlemesinin spec'i ve planı varsa onlar da bu
  istisnayla `DEV`'e girer; `Source:` alanına kullanıcı isteğinin tarihi yazılır. Bunun dışında kod,
  test, migration ya da yapılandırma değişikliği bu istisnaya girmez; o işler Jira dalında ve spec ile yürür.
- **No branch without a spec** — iş kaydı (Jira) ve spec birlikte yürür; spec dosyasında dal adı geçmez.
- Önemsiz değişiklik ve bug fix de kendi Jira anahtarının dalında yapılır.
- Kirli çalışma ağacında güvenli dal değişimi mümkün değilse değişiklik yapma, uyumsuzluğu raporla.

## Commits
- Conventional Commits, Türkçe özet, plan adımı referansıyla:
  `feat(sync): tanım kanalına parça doğrulaması eklendi [plan 0007/3]`.
  Türler: `feat`, `fix`, `docs`, `chore`, `refactor`, `test`, `perf`; kapsam modül adıdır.
  Modül dışı süreç ve belge işinde kapsam `anew`'dur.
- Özet **yapılmış işi** söyler, yapılacak işi değil: fiil geçmiş zamandadır.
  Yanlış: `… commit izni ver`, `… doğrulaması ekle`. Doğru: `… commit izni verildi`, `… doğrulaması eklendi`.
- Gövde isteğe bağlıdır; yazılırsa "ne" değil "neden"i anlatır.
- `/new-feature` akışında bir iş **tek commit**tir: kod, testler, iş dosyaları ve `specs/done/`'a
  taşınan spec birlikte, teslim adımında atılır. Plan referansı `[plan NNNN]` olur. Geliştirme
  dilimleri commit atmaz. The agent writes the message; the ship approval is the human's approval.
- İlgisiz dosya düzenlenmez ve stage edilmez; çalışma ağacındaki kullanıcı değişiklikleri korunur.

## Forbidden
- Direct commits to the integration branch (`DEV`) or to `master`. Tek istisna: yukarıdaki
  "Belge ve süreç işi" kuralı.
- Force push, history rewriting on shared branches. Undo = `git revert` (see recovery R-11).
- `git stash`: commit edilmemiş çalışmayı sessizce kaldırır. Baseline karşılaştırması için sırasıyla
  stack trace → `git diff` / `git log -p` → gerekirse `git worktree add` ile ayrı klasör.
- `git reset --hard` ve kullanıcı değişikliklerini geri alan komutlar.
- Riskli her git veya dosya işleminden önce `git status --short --branch`.

## Trivial changes
<!-- Applies only to requests the change-request triage rubric (workflows/change-request.md)
     classifies as TRIVIAL: no acceptance criterion changes, no shared code. -->
- Policy: **(1) PR + bağımsız inceleme, spec yok.** Ekip fiilen tek geliştirici olduğu için
  "bir reviewer" ayrı oturumdaki salt okunur inceleme ajanıdır; bulguları insan ayıklar.
- Always: one narrow commit, `scripts/check` green. A second file or a new test means re-triage.

## Pull requests
- PR template checklist completed; `scripts/check` ve `scripts/doctor --strict` yerelde yeşil ve çıktısı PR
  açıklamasında (CI otomatik çalışmaz, `docs/decisions/0007`); **merge commit** ile birleştirilir (squash yok).
