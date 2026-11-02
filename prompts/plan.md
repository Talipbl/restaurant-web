# Prompt: Plan

```
Role: Analyst (after the spec, same stage). Read specs/active/<NNNN>-<name>.md, docs/architecture.md (the layers you touch),
docs/testing.md and the docs/pitfalls.md sections for the areas you touch; docs/security.md when the
spec's risk table says auth or isolation. Produce specs/plans/<NNNN>-plan.md from
specs/plans/TEMPLATE.md. Do not restate the spec — link to its sections:

- Files to change/add, path by path (this is the blast radius — be honest).
- Ordered, commit-sized steps. Each step names its object and place: a file path or a command
  (docs/writing.md Y4).
- Risks and points you are NOT sure about — each opens with "Öneri:", then the rationale (Y5).
- Criterion ↔ proof map: for every acceptance criterion, ONE of: an existing test (name it), a new
  test (only when docs/testing.md "Ne zaman test yazılır" requires it; at most one method per
  criterion, data variants as [InlineData]), or a reproducible observation.

WRITE NO CODE. Present the spec and the plan together and stop for one approval; the approval
also starts the build. If the spec has a gap or conflicts
with docs/, say so now (recovery R-10) — not during build.
```
