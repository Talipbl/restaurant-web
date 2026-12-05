# Segments — the feature workflow, one stage at a time

A **segment** is one stage of the feature workflow run as a unit: it checks its entry condition,
does its work with the referenced prompt, stops at its gate, and ends with a **handoff** written to
files. This project runs in **lite** mode: `/new-feature` runs every segment itself in one session
(`docs/decisions/0017`); calling a segment command directly is for resuming at a specific stage.

**Segments always stop; /new-feature flows only as far as the mode allows.**

## Contract (every segment)

1. **Entry check** — verify the condition below from *files*, never from chat. Hard checks
   refuse with the exact message; soft checks warn and ask whether to proceed.
2. **Work** — run the referenced prompt as written.
3. **Gate** — stop and wait for the human where marked. Nothing is applied without approval.
   The approval request follows `docs/writing.md` İ1 and İ6–İ9: recommendation first, one
   decision per item, asked by its consequence.
4. **Handoff** — finish with a summary that names the artifact, its status, and the line
   `Next: <segment> — <who runs it>`. Then **stop**. Never start the next segment.
   Every claim in the summary carries one label (İ3): Doğrulandı / Doğrulanmadı / Varsayım.

Handoffs travel through files: the spec's `Status`, the plan's `Approved by / on` line, the
working tree, and the work files next to the plan (`specs/plans/README.md`). Within one session the
next segment continues with what the session already knows; a new session starts from these files.

## The segments

| Segment | Role | Entry check | Prompt(s) | Gate | Sets | Handoff |
|---|---|---|---|---|---|---|
| **ANALYZE + PLAN** | Analyst | *Hard:* no twin — if a spec in `specs/active/` matches the request, offer to resume it; never open a second spec for the same work. New number = highest in `active/`, `done/`, `plans/` + 1. | `prompts/clarify.md` (folded into the draft), `prompts/spec.md` (incl. self-critique), then `prompts/plan.md` | **One approval for spec + plan.** The approval also starts BUILD. | spec `Status: Approved` + plan `Approved by / on: <name>, <YYYY-MM-DD>` (ask for the name; propose `git config user.name`) | `Next: BUILD — Developer` |
| **BUILD** | Developer | *Hard:* plan's `Approved by / on` holds a name and date (empty, `—`, or comment only = not approved). Else refuse: **"Plan not approved — run ANALYZE + PLAN and get the approval recorded first."** | `prompts/build.md` | — (deviation → R-07) | spec `Status: In progress` before the first change; `NNNN-devir.md` only if the work continues in another session; **no commits** | changed files vs. plan list + real `./scripts/check` output · `Next: VERIFY — QA` |
| **VERIFY** | QA | *Soft:* every planned step is done (plan steps vs. the working tree). | `prompts/verify.md` | — | `NNNN-verify.md` (no production code) | criterion ↔ evidence table · `Next: SHIP — human` (or BUILD for gaps) |
| **SHIP** | The session, on ship approval | *Hard:* `NNNN-verify.md` has no open gap, or the human accepts each listed gap. | — | **Ship approval** — it authorizes the one commit | spec `Status: Shipped`, moved to `specs/done/`; one commit with code + spec move | commit hash · push/PR only on request |

The CHANGE lane of `change-request.md` runs these same segments with `specs/TEMPLATE-mini.md`
as the spec (Source mandatory, changed + preserved criteria); entry checks and gates are identical.

Gaps found by VERIFY go back to BUILD; VERIFY then re-runs for those gaps only.
More than 3 rounds → R-06. A manual `/review` stays available outside the flow.

## Enforcement outside the agent

`./scripts/doctor` warns on a plan whose spec is not Approved / In progress / Shipped, and on a
spec `In progress` whose plan has no recorded approval. CI does not run automatically
(`docs/decisions/0007`): the gates hold only if someone runs the command.
