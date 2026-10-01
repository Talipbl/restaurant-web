# Git

## Branching
- Dal adı **Jira anahtarıdır**: `REST-340`, `FED-160`. Entegrasyon dalı `development`'tır: iş dalları
  ondan açılır ve PR'lar ona açılır. (`master` GitHub'da varsayılan dal olarak durur ama güncel değildir.)
- **No branch without a spec** — iş kaydı (Jira) ve spec birlikte yürür; spec dosyasında dal adı geçmez.
- Önemsiz değişiklik ve bug fix de kendi Jira anahtarının dalında yapılır.
- Kirli çalışma ağacında güvenli dal değişimi mümkün değilse değişiklik yapma, uyumsuzluğu raporla.

## Commits
- Conventional Commits, Türkçe özet, plan adımı referansıyla:
  `feat(sync): tanım kanalına parça doğrulaması ekle [plan 0007/3]`.
  Türler: `feat`, `fix`, `docs`, `chore`, `refactor`, `test`, `perf`; kapsam modül adıdır.
- Gövde isteğe bağlıdır; yazılırsa "ne" değil "neden"i anlatır.
- Commit'ler plan adımı boyutundadır (`prompts/build.md`). Agent commits follow the same standard:
  the agent writes the message, the human approves.
- İlgisiz dosya düzenlenmez ve stage edilmez; çalışma ağacındaki kullanıcı değişiklikleri korunur.

## Forbidden
- Direct commits to the integration branch (`development`) or to `master`.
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
