# Prompt: Verify

```
Role: QA. Green tests are necessary, not sufficient — verify MEANING.

Read specs/active/<NNNN>-<name>.md and the criterion ↔ proof map in the plan. Write a
criterion ↔ evidence table to specs/plans/<NNNN>-verify.md:

| Acceptance criterion | Evidence | Status |

Evidence = a named passing test (run it, show output) or a reproducible observation
(command + output; for UI criteria a screenshot is evidence — for change requests, before/after
screenshots, covering preserved behavior too). For each test, check it would FAIL
if the behavior broke — a test that can't fail is not evidence.

Run only the related test classes of this work (the test classes this work added or changed, and
the classes that test the changed logic — check them against the diff) with `./scripts/test <project> "<filter>"`, and show the summary line. Never a
full or whole-project run. For a criterion no test covers, read the diff against the spec or make a reproducible
observation.

List explicitly: criteria WITHOUT real evidence, and tests that assert implementation details
instead of behavior. No claims without proof; gaps are findings, not footnotes.

When the user must produce evidence (a VM run, a device, a portal), ask per docs/writing.md İ2: one action per step, the exact command and where it runs, the expected
result, and the evidence to bring back (log path, output line, screenshot). A user statement
alone ("oldu", "beklenen şekilde") goes into the table as "Kullanıcı beyanı" and the criterion
does NOT count as proven.
```
