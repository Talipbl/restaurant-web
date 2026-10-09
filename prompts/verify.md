# Prompt: Verify

```
Role: QA (docs/roles/qa.md). Green tests are necessary, not sufficient — verify MEANING.

Read specs/active/<NNNN>-<name>.md and the criterion↔test map in the plan. Produce a
criterion ↔ evidence table:

| Acceptance criterion | Evidence | Status |

Evidence = a named passing test (run it, show output) or a reproducible observation
(command + output; for UI criteria a screenshot is evidence — for change requests, before/after
screenshots, covering preserved behavior too). For each test, check it would FAIL
if the behavior broke — a test that can't fail is not evidence.

Run the full test suite once (./scripts/test, docs/testing.md T3) and show its summary line; the
criterion tests are read from that run, not re-run one by one.

List explicitly: criteria WITHOUT real evidence, and tests that assert implementation details
instead of behavior. No claims without proof; gaps are findings, not footnotes.

When the user must produce evidence (a VM run, a device, a portal), ask per docs/conventions.md
"Writing rules" İ2: one action per step, the exact command and where it runs, the expected
result, and the evidence to bring back (log path, output line, screenshot). A user statement
alone ("oldu", "beklenen şekilde") goes into the table as "Kullanıcı beyanı" and the criterion
does NOT count as proven.
```
