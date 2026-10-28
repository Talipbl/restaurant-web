# Spec NNNN — <short name>
<!-- Small behavior changes use TEMPLATE-mini.md — brevity is sanctioned, discipline is not. -->
<!-- Write the content in the document language from AGENTS.md. Headings, field labels and Status
     values stay English: scripts/doctor and the segment entry checks read them. -->

- Status: Draft | Approved | In progress | Shipped
  <!-- State machine (who moves it): Draft → Approved (human approval, end of /analyze)
       → In progress (Developer, when /build starts) → Shipped (human, at ship, when the file
       moves to specs/done/). /plan refuses to run unless the status is Approved. -->
- Mode: lite | strict (from AGENTS.md at creation time)
- Plan: `specs/plans/NNNN-plan.md`

## Intent
<!-- 3–5 sentences, BUSINESS language: who wants this and why; what success looks like;
what is deliberately NOT being done. Decisions from clarifying questions are folded in here. -->

## Requirements
<!-- Behavior, not technical solutions. No endpoints, tables, or caches here — the plan owns "how".
     Writing: docs/writing.md Y1 (one term, one meaning; domain.md names) and
     Y3 (no unmeasurable qualifiers: "gerekirse", "uygun", "hızlı" → a number or a concrete condition). -->

## Constraints & out of scope
<!-- Hard limits (performance targets, compliance) and conscious V1 exclusions. -->

## Risk areas
<!-- Shows where the plan and VERIFY must look closer; with any "Evet" the user may run /review.
     Answer every row: Evet / Hayır / Dolaylı, with a one-line reason. No table = risk assumed. -->
| Area | Touched | Why |
|---|---|---|
| Kiracı/şube izolasyonu | | |
| Senkron/replikasyon | | |
| EF migration | | |
| Auth/CSRF | | |
| Kutunun çevrimdışı çalışması | | |

## Acceptance criteria
<!-- Each line independently testable. Cover the happy path, boundaries, empties, and error cases.
     At most 15 criteria — more means the work should be split into two specs.
     Writing: docs/writing.md Y2 — one behavior per criterion; conditions proven by the same test
     may share a criterion. Y3 — no unmeasurable qualifiers. -->
- [ ] AC-1 —
- [ ] AC-2 —
- [ ] AC-3 —

## Definition of Done
- [ ] Every acceptance criterion mapped to proof (test or reproducible observation)
- [ ] `scripts/check` green
- [ ] Independent verification by QA done; every gap fixed or accepted by the human
- [ ] Docs / ADRs updated if behavior or architecture changed
- [ ] Learning pass only if a trigger occurred (`docs/conventions.md` "Öğrenme turu"); otherwise skip this line
- [ ] Spec moved to `specs/done/` in the same commit as the code (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | |
| Fix rounds | |
| Review findings: real / noise | |
| Regressions introduced | |
| Bugs escaped to production | |
