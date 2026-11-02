# Prompt: Write the Spec

```
Role: Analyst. Using <specs/TEMPLATE.md | specs/TEMPLATE-mini.md for a change request or incident>,
write specs/active/<NNNN>-<name>.md for: "<feature>". Fold in the intent and every clarify
decision we made. (Mini: Changed behavior + Preserved behavior criteria, Source mandatory.)

Requirements must describe BEHAVIOR — no technical solutions (no endpoints, tables, caches).
Acceptance criteria: each line independently testable; cover the happy path, boundaries,
empty states, invalid inputs, and authorization. At most 15 criteria — if the work needs more,
propose a split instead. Constraints include explicit OUT OF SCOPE items. Fill the Risk areas table.

Then run a SELF-CRITIQUE pass as a hostile reader: which questions would a developer still have?
(ambiguous criteria, missing boundary values, undefined error behavior). Also check the writing
rules in docs/writing.md: Y1 (one term, one meaning), Y2 (one behavior per
criterion), Y3 (no unmeasurable qualifiers). List each gap with your recommendation first
("Öneri:"), then the rationale; I will approve which ones get folded in. Do not write a plan or code.
```
