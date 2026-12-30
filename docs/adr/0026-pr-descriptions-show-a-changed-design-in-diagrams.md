# PR descriptions show a changed design in before and after diagrams

## Status

Accepted. Amends [ADR 0015](0015-pr-descriptions-set-a-risk-level.md): the description gets one more section, and the reviewer checks it.

## Context

The owner approves pull requests mostly from the description. ADR 0015 fixed its parts and their order, with no place for diagrams, so a changed design was explained in prose only. In [PR 123](https://github.com/LasseBoerresen/Mayday/pull/123) the owner had to ask for diagrams ([MAY-182: Need: Pull request descriptions show a changed design in before and after diagrams](https://linear.app/mayday-robot/issue/MAY-182/need-pull-request-descriptions-show-a-changed-design-in-before-and)).

## Decision

The rule is in `CLAUDE.md`, Pull requests, which is the authoritative text. In summary:

- A PR that adds, removes or moves a production type, or changes a dependency between types, shows before and after class diagrams.
- A PR that changes the order of calls between types or scripts, or who makes them, shows before and after sequence diagrams.
- The diagrams are fenced Mermaid, show only the types or scripts the change touches, and sit in `## Design, before and after`, right after the top block. The owner reads them at every risk level.
- A new design that had no "before" shows only the "after". A PR that changes neither structure nor calls has no such section.
- The reviewer reports a required diagram that is missing, or a diagram that contradicts the code, as Minor. It does not ask for diagrams the rule does not require.

## Alternatives Considered

- **Diagrams in every description.** Most changes alter no design, and an empty or trivial diagram costs reading time.
- **Only the "after" diagram.** The owner would have to find the difference from memory or from the code.
- **Test types count too.** Almost every PR adds a test class, so nearly all would need a class diagram that says nothing about the design. `## Test changes` already lists tests.
- **A missing diagram is Major.** It would use up the 3 reviews of ADR 0014 on presentation, while the code is right.
- **Generate the diagrams from the code.** A tool cannot tell which types matter to the change, and it would be one more thing to maintain.

## Why

A structure or an order of calls is quicker to grasp from two small pictures than from prose, and the difference between them is the change the owner approves. Tying the section to what changed keeps it out of the PRs that do not need it.

## Consequences

- Benefits: the owner sees how a change alters the structure or the flow before reading any code.
- Costs: the authoring session draws the diagrams and keeps them current after review fixes. The reviewer prompt is longer.
- Limitations: whether a PR needs a diagram, and whether a diagram matches the code, is judged by the reviewer, not computed. A Minor finding may be declined with a reason.

## Related Components

[repository root](../../README.md), [scripts](../../scripts/README.md)

## Related ADRs

[0010](0010-local-claude-review-of-every-pull-request.md), [0014](0014-authoring-session-follows-the-review.md), [0015](0015-pr-descriptions-set-a-risk-level.md)

## Related Findings

None recorded.

## Related Root Causes

None recorded.
