---
description: "Chainer: in lite mode runs the segments with gate approvals; in strict mode refuses and redirects to the segment commands"
argument-hint: short feature description
---
Read the Mode line in AGENTS.md first.

**Mode: strict** — refuse before starting any stage. Reply exactly with:
"Mode is strict: stages are role-owned. Analyst starts with /analyze; subsequent roles run
/plan, /build, /review, /verify in their own sessions." Then stop.

**Mode: unset** — stop; bootstrap has not run (/bootstrap).

**Mode: lite** — orchestrate ANALYZE + PLAN → BUILD → VERIFY → SHIP for: $ARGUMENTS
Read workflows/orchestration.md and follow it: you are the orchestrator. Read the entry checks in
workflows/segments.md only when you need one. Delegate each stage to its subagent with the model
and effort the matrix gives (never above Opus / high); never run a stage yourself. Give each
subagent only the files its brief lists. Stop at the two gates — spec + plan approval, ship
approval — and continue only on explicit approval; the first starts BUILD, the second authorizes
the single commit. Relay every KAPI block to the user and resume the same subagent with the
user's answer, quoted.
