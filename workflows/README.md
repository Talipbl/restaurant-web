# Workflows

A workflow is the *process*: steps, roles, gates, and evidence. Each step points to the prompt it
uses (`prompts/…`) — workflows never copy prompt text, so there is exactly one source of truth.

| Workflow | Use when |
|---|---|
| `bootstrap.md` | First run: adapt this workspace to your project (new or existing). |
| `feature-development.md` | Any new behavior. |
| `segments.md` | The feature workflow one stage at a time: entry checks, gates, handoffs, the chainer rule. Adapters map their commands onto it. |
| `bug-fix.md` | Something works incorrectly. Reproduction comes before the fix. |
| `change-request.md` | A behavior that exists must change. The most common enterprise work item. Triage rubric: deviation from the agreed behavior → bug; a criterion changes or appears (or shared code is touched) → mini-spec lane; otherwise trivial. |
| `refactor.md` | Structure changes, behavior doesn't. |
| `incident.md` | Production is on fire. Stabilize first, learn after. |

## Legend

- **[GATE: human]** — a human decision. Never automated, in any mode.
- **[GATE: human — strict]** — required in strict mode; in lite mode the agent states its
  assumption and proceeds unless you object.
- **[GATE: light]** — asked in every mode, but in lite it is a quick yes/no (spec approval): it is
  never skipped, because it is the entry condition of the next segment.
- **Role:** who executes the step (see `docs/roles/`). In strict mode, role = separate session.
- **Evidence:** what must exist before the step counts as done.

## Mode

This project runs in **lite** (`AGENTS.md`): `/new-feature` runs the segments itself, in one
session with no subagents, and asks at two gates — spec + plan approval (it also starts the build)
and ship approval (it authorizes the single commit). The same session verifies, from real command
output; an independent review runs only on `/review` (`docs/decisions/0017`). Strict mode (one role
per session) is not used here; its rules live in the ANEW template.

**Segments always stop; /new-feature flows only as far as the mode allows.**

## Skills used inside the workflows

| Step | Skill | When |
|---|---|---|
| Incident, ASSESS → POSTMORTEM | `engineering:incident-response` | `incident.md` step 1 and the postmortem |
| Ship, before the PR | `engineering:deploy-checklist` | the change has an EF migration or a box update |
| Code search in any segment | `codebase-memory` (MCP) | before Grep/Glob over C# code |
| Jira fields, comments, transitions | Atlassian Rovo (MCP) | only the fields the step needs |

If things go wrong at any step, don't improvise: `prompts/recovery/README.md` has the ramp.
