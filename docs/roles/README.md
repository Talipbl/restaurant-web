# Roles

Roles are bound to **responsibility, not technology**. The core principle they encode:
*the mind that produces cannot audit itself.* Mechanically: **role = session.** You don't need a
different tool — a second window/terminal (or a read-only subagent) is enough.

## Assuming a role

Start the session with one line:

```
Your role: <Analyst|Developer|Reviewer|QA>. Read docs/roles/README.md and <role>.md.
Assume the role for <spec/feature>. Tell me in two sentences who you are and what you may NOT do.
Start only after my confirmation.
```

**Role gate:** if the answer doesn't state the role's prohibitions (a Reviewer not saying
"I cannot write code"), the role hasn't landed — fix the card or re-assume before starting.

## Session rules

1. Every new spec/feature → a fresh session (strict: one per role; lite: `/new-feature` carries
   the feature through one session, VERIFY included — `docs/decisions/0017`). Context lives in
   files, not in chat history.
2. A review the user asks for (`/review`) → a clean, read-only Reviewer. Never review inside the
   builder's session — the auditor who has read the builder's "here's why I did it" starts convinced.
3. Fixes happen in the Developer session; in lite the same session re-runs VERIFY for the fixed gaps.
4. Hat switches inside one session (Analyst → Developer) are **announced**, never silent.
5. **Handoffs travel through FILES and status fields, never through chat.** A new role starts a
   new session and reads the files: the spec's `Status`, the plan's `Approved by / on` line, the
   diff, the review report. Segment commands end with a handoff summary and stop.
6. In **strict** mode, role separation is mandatory. In **lite** mode every role runs in one
   session; an independent review runs only on `/review`.

## Shared rules (all roles)

- Read `AGENTS.md` first; follow the operating mode's gates.
- Use the languages set in `AGENTS.md`: converse in the chat language; write specs, plans, ADRs
  and reports in the document language. Field labels and status values stay English (protocol).
- No claims without evidence; no completion reports without proof.
- **Proposal rule:** every question, option, or finding is presented with your own recommendation
  and rationale. The human decides; nothing is applied without approval.
- On ambiguity or docs/code conflict: stop — recovery ramp R-10 (`prompts/recovery/ambiguity.md`).
