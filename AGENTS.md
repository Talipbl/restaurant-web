# AGENTS.md — Restaurant.Web proje kuralları

Çok kiracılı, çok şubeli restoran platformu: ABP (.NET 10) modüler monolit. İki host — bulut
(`apps/Restaurant.Web`) ve şube kutusu (`apps/Restaurant.BranchBox`) — aynı modülleri ve tek şemayı
kullanır. **Kiracı/şube izolasyonunu delen her bulgu P0'dır.** Bu dosya yön levhasıdır: kural kopyalamaz, gösterir.

## Operating mode

**Mode: lite** — every workflow honors its gates (`workflows/README.md`).
**Start work** with `/new-feature` in lite (it chains the segments and asks at each gate) or with
`/analyze` in strict (one segment per role). Segment commands always stop (`workflows/segments.md`).
**Language: chat=tr · docs=tr** — protocol fields stay English (`docs/conventions.md`).
**Writing:** specs, plans, ADRs and every message to the user follow `docs/writing.md` — recommendation first, consequences not process/code names, no literal translations.

## Invariant rules (these survive bootstrap — never delete or weaken them)

1. **No spec, no code.** Every piece of work starts as a spec in `specs/active/` (from `specs/TEMPLATE.md`).
2. **Plan before build.** A human approves the plan before any code is written.
3. **Verification is proof, not opinion.** The session that builds also verifies: every acceptance criterion is mapped to real command output in `specs/plans/NNNN-verify.md`; a criterion without proof stays open. An independent review runs only when the user asks (`/review`, read-only). Rationale: `docs/decisions/0017`.
4. **Evidence over claims.** "Done" requires `scripts/check` green and every acceptance criterion mapped to proof. Never claim completion without showing evidence.
5. **Tests are protected.** Weakening asserts, deleting or skipping tests to get to green is forbidden — always.
6. **Proposal rule.** Every question, option, or finding comes with your own recommendation and rationale. The human decides; nothing is applied without approval.
7. **Shipped specs are immutable.** Files under `specs/done/` are never edited.
8. **Uncertainty is surfaced, not assumed.** On ambiguity or a docs/code conflict: stop and use the matching recovery ramp (`prompts/recovery/`).

## Where things live

| What | Where |
|---|---|
| Architecture & boundaries | `docs/architecture.md` |
| Domain language & business rules | `docs/domain.md` |
| Coding conventions & working style | `docs/conventions.md` · writing rules (spec, plan, chat): `docs/writing.md` |
| **Pitfalls — read the matching section before touching an area** | `docs/pitfalls.md` |
| Testing rules | `docs/testing.md` |
| Security rules | `docs/security.md` |
| Git & branching rules | `docs/git.md` |
| Decisions with rationale (ADRs) | `ADR.md` (≤ 2026-10-01, tarihsel taban) · yeni: `docs/decisions/` |
| Roles (who may do what) | `docs/roles/` |
| Specs & plans | `specs/active/` · `specs/plans/` · shipped → `specs/done/` |
| Human-only guides — agents do not read them; they are updated only when the user or a spec asks | `KUTU-REHBERI.md` |
| Processes, prompts & recovery ramps | `workflows/` · `prompts/` · run/deploy: `README.md` |
| Work files next to a plan (verify table, handoff note) | `specs/plans/README.md` |
| The single verification command | `scripts/check` (derleme) · ilgili testler: `scripts/test <proje> "<filtre>"`, tam koşu yok (`docs/testing.md`) |
