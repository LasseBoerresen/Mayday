# Issues and pull requests name the vision outcome they serve

## Status

Accepted. The rules for issues, pull request descriptions and risk levels are in force. The reviewer's vision checks are in its prompt, and the `pre-push` hook checks a vision change's scope. Amends [ADR 0015](0015-pr-descriptions-set-a-risk-level.md)'s top block and risk criteria.

## Context

Agents planned from the current task and the current code, not from where the robots are headed ([MAY-113: Need: human and ai agent developers are better aligned with the short, medium and long term visions of the Mayday project](https://linear.app/mayday-robot/issue/MAY-113/need-human-and-ai-agent-developers-are-better-aligned-with-the-short)). For example, `Stance` and reach were built over posture-map lookups with no stated next step, while the owner had planned learned leg kinematics. The repo had no written vision, and the text agents did read pointed away from it.

The vision is now written down in three files, [the project's](../../VISION.md), [Mayday's](../../Mayday/VISION.md) and [Ellie's](../../Ellie/VISION.md), and `CLAUDE.md` loads a summary in every session. Loading it is not enough: nothing yet asks an agent to check its plan against the vision, and nothing shows the owner which outcome a change serves.

## Decision

The rules are in `CLAUDE.md` (Vision, Linear issues and Pull requests), which is the authoritative text. In summary:

- **Issues name their outcome.** An issue's description starts with `**Vision:**` and a link to the vision outcome it serves, or, once the user approves it, the same `drifts from` or `none` forms as a pull request. Before an agent starts or creates an issue, it checks how the issue fits the vision, and asks the user when no outcome fits, or when the issue conflicts with a non-goal or a higher-ranked purpose.
- **Pull requests name their outcome.** The top block gets a `**Vision:**` line after `**Risk:**`: the outcome served, or `drifts from <outcome>: <reason>` when the PR knowingly goes against the vision, or `none (<reason>)` for a PR that serves no outcome, such as a chore. A knowing drift also gets a `> [!WARNING]` alert under the top block, which does not count toward its 5 lines.
- **Risk levels.** Knowingly drifting from the vision is High. Removing a purpose, outcome or non-goal from a vision file is Critical. Any other change to a vision file is High, because it changes a need.
- **Vision changes stand alone.** Only the user changes a vision file, in a pull request that changes nothing else.
- **Seams.** A seam the task does not strictly need is allowed when the feature is hard to test without it, or when a strategy planned in a vision file or in a Linear issue the user accepted will replace the current one. An issue an agent files in the same session does not count as planned.
- **The reviewer checks the vision.** It reads the vision files and reports a Major finding, starting with `Vision drift:`, when a pull request contradicts a non-goal or a higher-ranked purpose without a `drifts from` line, bypasses or duplicates a planned seam, hard-codes a mechanism the vision says will be replaced without writing that down, or changes a `VISION.md` together with any other file. A missing or wrong `**Vision:**` line is Minor. A seam allowed by the seam rule is not "bigger than the issue needs".
- **The `pre-push` hook keeps vision changes apart.** It fails a push whose branch changes a `VISION.md` together with any other file, documentation included, before its documentation-only shortcut. It compares the whole branch with its merge-base with `origin/master`, so a vision change pushed earlier is still seen.

## Alternatives Considered

- **A coloured callout naming the outcome in every top block.** An alert takes at least 2 lines, so the top block would outgrow its 5 lines. A one-line `**Vision:**` entry mirrors `**Risk:**`, and colour is kept for the case that needs attention, a knowing drift.
- **Block a merge on a vision conflict.** Only a model can judge a conflict, so a blocking check would sometimes block good work on a misjudgement. The reviewer's finding stays advisory, as ADR 0010 intends. The one deterministic case, a vision change mixed with other changes, is the one the `pre-push` hook blocks.
- **Grade any drift the reviewer sees as Major.** A planned simplification and drift look the same in a diff, and what was left out cannot be seen there. Vague Majors would use up the 3 reviews of ADR 0014. Only the checkable cases are Major.
- **Check the vision only at review time.** The failure happens when an issue is planned, and a fixup commit cannot fix a plan. The issue-time check catches it first; the review is the backstop.
- **Short outcome IDs** such as `MD-1`. They survive a renamed heading but add a second name to keep in sync. Heading links are used until renames break them.
- **Link the outcome on the pull request's branch.** Pull requests merge by rebase and their branches are deleted, so such a link dies after the merge. Links point at `master`; a link to an outcome the same pull request adds works once it merges.
- **Tag every existing Linear issue with an outcome.** Done as issues are started or created, not as a sweep.
- **Import the full vision files into `CLAUDE.md`.** They would cost context in every session and every review, and the reviewer's Read tool does not expand imports.

## Why

The vision only steers work if it is checked where the work is decided, when an issue is planned, and shown where the owner decides, in the pull request's top block. Naming one outcome per issue and pull request is small enough to do every time, and it gives the reviewer something it can check instead of a judgement of intent. Keeping the vision files apart from other changes means a pull request is never graded against a vision it edits itself.

## Consequences

- **Benefits:**
  - The owner sees at L0 which outcome a pull request serves, and a knowing drift stands out in colour.
  - An agent asks before planning work that fits no outcome or conflicts with the vision.
  - A seam for a planned strategy is no longer "bigger than the issue needs".
- **Costs:**
  - One more line in every issue and pull request description.
  - Questions to the user when an issue fits no outcome.
- **Limitations:**
  - The reviewer's vision findings are judged, not computed, and it sees only the diff and the description.
  - Outcome links break when a heading is renamed.
  - `**Vision:** none` can become a habit. The reviewer can only check the reason given.
  - The reviewer reads the `CLAUDE.md` of the pull request's head, so a pull request that edits these rules is graded by its own text, as with ADR 0015.

## Related Components

[repository root](../../README.md), [scripts](../../scripts/README.md)

## Related ADRs

[0010](0010-local-claude-review-of-every-pull-request.md), [0014](0014-authoring-session-follows-the-review.md), [0015](0015-pr-descriptions-set-a-risk-level.md)

## Related Findings

None recorded.

## Related Root Causes

None recorded.
