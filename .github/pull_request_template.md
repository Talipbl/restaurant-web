## Spec
<!-- specs/active/NNNN-<name>.md — a PR without a spec should not exist (AGENTS.md rule 1). -->
- Spec: `specs/done/NNNN-<name>.md` — Status: Shipped <!-- moved in the same commit as the code -->
- Plan: `specs/plans/NNNN-plan.md`
- Or, for lanes without a spec file (AGENTS.md rule 1 still holds — this is the spec's equivalent):
  bug fix → report + reproduction test: <!-- report id + test name --> · trivial change → work item
  + `docs/git.md` policy: <!-- work item -->
- Produced via: <!-- lite: /new-feature chain · strict: segment sessions (/analyze … /verify) · bug-fix · trivial -->

## What & why
<!-- 2–3 sentences. -->

## Gate records (copied from files, not from memory — workflows/segments.md)
- Plan approval line, verbatim from the plan: `Approved by / on: `
- Verify table: <!-- specs/plans/NNNN-verify.md — produced by the QA agent, independent of the builder -->

## Gates
- [ ] Spec was `Approved` before the plan; plan approval is recorded in the plan file (above)
- [ ] `./scripts/check` green locally — output pasted below (CI does not run automatically, docs/decisions/0007)
- [ ] Independent verification done by QA; every gap fixed or accepted by the human
- [ ] Every acceptance criterion has evidence (criterion ↔ evidence table above or in the spec)
- [ ] Docs / ADRs updated if behavior or architecture changed
- [ ] No tests weakened, deleted, or skipped
- [ ] `./scripts/doctor --strict` passes locally (nothing enforces the spec/plan gates automatically)

## Evidence
<!-- Paste the check output summary. -->
