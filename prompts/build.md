# Prompt: Build

```
Role: Developer. Execute the APPROVED plan specs/plans/<NNNN>-plan.md, step by step.

- Work on the branch docs/git.md prescribes (the Jira key). Do not commit: the whole work is one
  commit at the ship step.
- Follow docs/conventions.md and docs/security.md; read the matching docs/pitfalls.md section first.
- Write only the tests the criterion ↔ proof map marks as new — tests assert behavior. No extra
  test methods (docs/testing.md "Ne zaman test yazılır").
- After each step run only the related test classes with `./scripts/test <project> "<filter>"`
  (docs/testing.md "Hangi testler çalışır"). Never a full or whole-project run. If an interface or
  test base class changed, build the affected test projects (`dotnet build`), do not run them.
- After each plan step: brief note on what you did. Needing to leave the plan? STOP → recovery
  R-07 (deviations are proposed, not smuggled). An approved deviation is applied to the plan
  itself, with one line in "Build sapmaları (onaylı)".
- Only if the work must continue in another session before ship, overwrite
  specs/plans/<NNNN>-devir.md (≤ 30 lines): status, last test result, unfinished work, known red
  tests, pending findings, and the related test classes of this work with their `./scripts/test` commands.
- Problems: compile/runtime error → R-01 · red test → R-02 · you created a regression → R-04.

Done means: all steps complete, ./scripts/check GREEN, changed-file list matches the plan.
Return: changed files + check output. Next: VERIFY in this session, from real command output.

§gaps — For gaps listed in specs/plans/<NNNN>-verify.md: fix ONLY those gaps, smallest change per
gap, no commits. After each fix, run the test classes of that gap. Never touch unrelated code.
```
