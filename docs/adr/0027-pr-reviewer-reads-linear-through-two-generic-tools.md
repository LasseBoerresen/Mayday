# The PR reviewer reads Linear through two generic tools

## Status

Accepted. Amends the tool list in [ADR 0012](0012-pr-reviewer-reads-linear.md); its boundary stands: read-only tools, named one by one.

## Context

[ADR 0012](0012-pr-reviewer-reads-linear.md) allowed the review session four tools of the owner's claude.ai Linear connector: `get_issue`, `get_project`, `list_issues` and `list_projects`. The connector no longer has them, so the names in `--allowedTools` match nothing and every lookup is refused. The review of [pull request 125](https://github.com/LasseBoerresen/Mayday/pull/125) reported this and could not compare the change with its issue.

A headless `claude -p --setting-sources user` session on 2026-12-30 saw the same server prefix, `mcp__claude_ai_Linear__`, with new names. `RetrieveEntities` reads any entity by ID, identifier or URL, and `SearchEntities` finds entities by text. The connector has no tool that reads only issues or only projects by ID.

## Decision

The review session may use `mcp__claude_ai_Linear__RetrieveEntities` and `mcp__claude_ai_Linear__SearchEntities`, and no other Linear tool. As before, there is no server-wide rule, no wildcard and no tool that writes, and a Pester test pins the list to exactly these two. The prompt tells the reviewer to read only the issues and projects that the pull request or its review mentions.

## Alternatives Considered

- Also allow `ListIssues`, `ListProjects` and `DescribeEntityTypes`: closer to the old four, but a headless session read an issue with its description, read its project and found another issue without them.
- Allow only `ListIssues` and `ListProjects`, which are limited to issues and projects: a narrower reach, but they list and filter rather than read an entity by its ID.

## Why

Two tools cover what a review needs: read the issue or project a pull request names, and find one it mentions without an ID. Both only read, so the reviewer still cannot change anything in Linear.

## Consequences

- Benefits: the reviewer can again check a change against its issue and give titled links.
- Costs: the tools are generic, so the reviewer is able to read more than issues and projects, such as documents, customers and the owner's own drafts and notifications. What it reads could end up in its comment. Only the prompt keeps it to issues and projects; the allowlist cannot.
- Limitations: the names are still fixed in the script, and the Pester test cannot see the connector. Another rename shows only as a refused lookup in a review.

## Related Components

[scripts](../../scripts/README.md)

## Related ADRs

[0010](0010-local-claude-review-of-every-pull-request.md), [0012](0012-pr-reviewer-reads-linear.md)

## Related Findings

None recorded.

## Related Root Causes

None recorded.
