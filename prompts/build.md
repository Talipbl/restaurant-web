# Prompt: Build

```
Role: Developer. Execute the APPROVED plan specs/plans/<NNNN>-plan.md, step by step.

- Work on the branch docs/git.md prescribes (the Jira key). Conventional Commits with plan references.
- Follow docs/conventions.md and docs/security.md; read the matching docs/pitfalls.md section first.
- Write the tests from the criterion↔test map as you go — tests assert behavior.
- Test runs follow docs/testing.md "Ne zaman hangi testler çalışır": after each step only the new
  and changed test classes (T1); once at the end of the build, the test project of every touched
  module (T2) — or the full run (T3) when that section's trigger list applies.
- After each plan step: brief note on what you did. Needing to leave the plan? STOP → recovery
  R-07 (deviations are proposed, not smuggled).
- Problems: compile/runtime error → R-01 · red test → R-02 · you created a regression → R-04.

Done means: all steps complete, ./scripts/check GREEN, changed-file list matches the plan.
Return: changed files + check output. Do not self-review; that comes next, independently.

§fixes — For triaged review findings: fix ONLY findings marked real, smallest change per finding,
one commit per finding referencing it. After each fix, the tests of that finding green (T1); at the
end of the round, the touched test projects green (T2). Never touch unrelated code.
```
