# specs/plans/

One plan per spec (`NNNN-plan.md`, from `TEMPLATE.md`). A plan is a proposal until a human
approval is recorded in its `Approved by / on` line. Build never starts from an unapproved plan
(`workflows/segments.md`, BUILD entry check; `scripts/doctor` warns, CI fails).

Plans stay here after ship — only the spec moves to `specs/done/`. A work's other files live next
to its plan, each with one purpose:

| File | Content | When |
|---|---|---|
| `NNNN-plan.md` | files, steps, open risks, criterion ↔ proof map, approval line; ~25 KB at most | every work |
| `NNNN-verify.md` | criterion ↔ evidence table from real command output, open gaps | every work, at VERIFY |
| `NNNN-devir.md` | ≤ 30 lines: status, last test result, unfinished work, known red tests, pending findings, related test classes with their `./scripts/test` commands | only when the work continues in another session before ship |
| `NNNN-inceleme-N.md` | review report | only when the user runs `/review` |

An approved deviation is applied to the plan itself and gets one line in "Build sapmaları
(onaylı)": `S-n — <what changed> — <who, date>`. Recovery R-09 state files (`NNNN-handoff.md`) also live here.
`scripts/doctor` reads only `NNNN-plan.md`.
