# Workflow: Feature Development

**Goal:** new behavior, from intent to shipped, with evidence at every gate.
*Changing a behavior that already exists? That is `change-request.md`.*

```
ANALYZE + PLAN → [approval: spec + plan] → BUILD (slices, no commits) → VERIFY → [ship approval] → SHIP (one commit)
```

The stages, their entry checks, prompts and handoffs are defined once in `segments.md`. In this
project `/new-feature` runs them all in one session, with no subagents (`docs/decisions/0017`). If something
goes wrong at any step: `prompts/recovery/README.md`.
