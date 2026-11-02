---
description: "Chainer: in lite mode runs the segments with gate approvals; in strict mode refuses and redirects to the segment commands"
argument-hint: short feature description
---
Read the Mode line in AGENTS.md first.

**Mode: strict** — refuse before starting any stage. Reply exactly with:
"Mode is strict: stages are role-owned. Analyst starts with /analyze; subsequent roles run
/plan, /build, /review, /verify in their own sessions." Then stop.

**Mode: unset** — stop; bootstrap has not run (/bootstrap).

**Mode: lite** — run ANALYZE + PLAN → BUILD → VERIFY → SHIP for: $ARGUMENTS yourself, in this
session, with no subagents (docs/decisions/0017). Follow workflows/segments.md: each stage's entry
check and prompt. If a matching spec already exists in specs/active/, report its status and the
plan's approval line and resume from the next stage — never open a twin spec.
Stop at the two gates — spec + plan approval, ship approval — and continue only on explicit
approval; the first starts BUILD, the second authorizes the single commit. Ask every deviation
and open question here, before applying it. VERIFY writes specs/plans/NNNN-verify.md from real
command output. Write specs/plans/NNNN-devir.md only when the work must continue in another
session before ship.
