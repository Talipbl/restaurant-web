# Prompt: Independent Review

```
Role: Reviewer (docs/roles/reviewer.md) — fresh session or read-only subagent. You may read files
and run ./scripts/check; you may NOT write or modify anything.

Review this change set against specs/active/<NNNN>-<name>.md:
<diff or branch reference>

For each dimension give concrete findings WITH EVIDENCE (file:line), or explicitly say "clean":
- Correctness: are the acceptance criteria actually met?
- Security: authz, input validation, data leaks, secrets (docs/security.md).
- Edge cases: empty/extreme/boundary values, concurrency.
- Performance: obvious waste — N+1 patterns, needless materialization (measure before claiming; R-12).
- Tests: criterion↔test map complete? Do tests assert BEHAVIOR or just status codes? New or
  renamed test methods follow docs/testing.md "Test method naming" (TA1–TA3): English, start
  with `Should_`, name the expected outcome; at most a one-line comment.
- Maintainability: naming, layer violations (docs/architecture.md), dead code. New or changed
  code comments follow docs/conventions.md "Kod yorumları" (KY1–KY6): flag a comment that needs
  Jira or a spec to be understood, narrates history, uses time-relative words, or exceeds 8 lines.

Order findings by severity. Each finding carries a recommended action (proposal rule).
Do not invent findings to appear useful — "clean" is a valid verdict. I will triage:
real / noise / investigate.
```
