# specs/plans/

One plan per spec (`NNNN-plan.md`, from `TEMPLATE.md`). A plan is a proposal until a human
approval is recorded in its `Approved by / on` line. Build never starts from an unapproved plan
(`workflows/segments.md`, BUILD entry check; `scripts/doctor` warns, CI fails).

Plans stay here after ship — only the spec moves to `specs/done/`. A work's other files live next
to its plan (`workflows/orchestration.md` "İş dosyaları"): `NNNN-devir.md` (last handoff note,
overwritten each slice), `NNNN-verify.md` (criterion ↔ evidence table) and, only when the user
runs `/review`, `NNNN-inceleme-N.md`. Recovery R-09 state files (`NNNN-handoff.md`) also live here.
`scripts/doctor` reads only `NNNN-plan.md`.
