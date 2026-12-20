---
name: deepen-architecture
description: Find the structure changes that make the next behavior change cheaper, for an upcoming issue or a named area. Looks for shallow modules to deepen and for dependency directions the build does not check, lists candidates in chat and in an HTML report, questions the user about the one they pick, and proposes it as refactoring commits or a Linear issue.
disable-model-invocation: true
---

# Deepen architecture

Find the structure changes that make the next behavior change cheaper: shallow modules to deepen, and dependency directions the build does not check. Never bend a layer to get depth.

This skill writes one report file in the temp folder and, once the user agrees, to Linear. It changes no code, tests or documents.

Use the terms in [VOCABULARY.md](VOCABULARY.md) exactly. Read it first.

## 1. Set the scope

- **The user named it:** an issue ("what should be tidied before this change"), a module, a namespace or a pain point. For an issue, read it and find the code its change will touch.
- **Otherwise:** run `git log --oneline --stat -200 -- "*.cs"`, ignore test projects, and start in the namespace the most commits touch.

Leave `Ellie/EllieMain` out unless the user names it.

## 2. Read the constraints

These are fixed inputs, not candidates.

Always:

- **Architecture** in the root `CLAUDE.md`, and [docs/architecture/README.md](../../../docs/architecture/README.md) for the project graph.
- The principles and non-goals in [VISION.md](../../../VISION.md).
- [ADR 0001](../../../docs/adr/0001-stable-robot-abstractions.md), [ADR 0002](../../../docs/adr/0002-hardware-adapter-boundary.md) and [ADR 0016](../../../docs/adr/0016-projects-are-deployment-units-and-namespaces-are-checked.md).
- `Mayday/Mayday/config.nsdepcop`: the namespace directions the NsDepCop analyzer enforces on every build of `Mayday/Mayday`, and of no other project.

For the scope:

- The `README.md` of each project it touches: dependency rules, invariants, any planned namespace layout.
- Other ADRs and the records in [knowledge/INDEX.md](../../../knowledge/INDEX.md) for that area.
- The robot's vision file ([Mayday](../../../Mayday/VISION.md), [Ellie](../../../Ellie/VISION.md)) and [CONTEXT.md](../../../CONTEXT.md) for domain names.

## 3. Explore, through two lenses

Spawn a sub-agent to read the code in scope and report findings with file paths. Give it `VOCABULARY.md`, the scope and the two lenses below. Confirm every finding by reading the code yourself.

**Depth lens**

- Where must a reader open many small modules to understand one concept?
- Where is an interface nearly as complex as its implementation?
- Where were pure functions extracted for testability while the defects are in the code that calls them?
- Where must two modules change together, because one knows the other's implementation?
- What is untested, or hard to test through its current interface?

Apply the deletion test (`VOCABULARY.md`) to each.

**Direction lens**

Report a direction problem only when it is one of the cases below. A breach of nothing but ADR 0016's planned namespace rules (an upward dependency, a sibling cycle, reaching into a sub-namespace, a base type that depends on its siblings, `Internal` used from outside) is never a candidate of its own, because today's code has many. Mention one only inside a candidate it is the cause of.

- A port owned by the outer side: an interface declared beside its adapter instead of beside the code that calls it.
- A `RobotDomain` abstraction shaped by one robot or one adapter (register layouts, a hexapod assumption, a Dynamixel unit of measure).
- A concrete adapter or device constructed outside a composition root.
- A type placed away from the concept it models, so its callers and its collaborators sit in different namespaces.
- In `Ellie/EllieMain`, when it is in scope: a layer direction from **Architecture** that nothing checks there.

## 4. Decide what becomes a candidate

**The bar.** A finding becomes a candidate only when the code confirms it and it has a named change it makes cheaper, or counted evidence: commits that changed the modules together, a test that needs hardware, a knowledge record. If nothing passes, tell the user what was scanned and stop.

**Each candidate carries:**

- **Kind:** Deepening (a merge or a seam removal) or Direction.
- **Files**, and the layer and namespace that own the module before and after.
- **Makes cheaper:** an open Linear issue or a capability gap from the robot's vision file, or "none known". Never the project's architecture gap; every candidate serves that one.
- **Evidence:** what was counted.
- **Seams** kept, added or removed, each with its reason below.
- **Tests:** which existing tests carry over.
- **Risk level** of its pull request under **Pull requests** in the root `CLAUDE.md`. A refactoring that leaves every test untouched is Low; a changed dependency direction is High.

Order candidates by a named change first, then by lowest risk level.

**Direction wins; depth decides the rest.** A deepening never merges modules from different layers, from different projects, or across a direction `config.nsdepcop` denies. It adds no violation of ADR 0016's planned rules or of a README's planned layout. It moves code into `RobotDomain` only when both robots use it. Any other merge is allowed.

When one layer rule is the cause of two or more candidates, add a candidate "reopen the ADR", labelled as such and rated Critical, because its pull request would loosen `config.nsdepcop` or an accepted ADR. List no other refactoring an ADR forbids.

**A seam stays, or is added, only for one of these reasons.** They are the seam rule in `VISION.md` plus what **Architecture** requires. Otherwise the seam is indirection and a candidate for removal.

1. The behavior is hard to test without it: hardware, time, files. A double that exists only because the seam exists does not count.
2. It keeps an inner layer free of a dependency on an outer one. One adapter is enough; the inner side owns the port.
3. A strategy planned in a vision file or in a Linear issue the owner has accepted will replace the current one. An issue filed in this session does not count. Ask the owner when acceptance is unclear.

**Tests.** Prefer a shape in which existing tests are re-pointed at the deepened interface with their assertions unchanged; that pull request is Medium. A test that cannot carry over is removed under the risk rules in `CLAUDE.md` (Critical, or High when the behavior it covers is removed too): say so in the candidate. The pre-push coverage ratchet already fails a push that leaves a covered line uncovered; do not run or repeat that check.

**Leave alone** what **Hard rules** in the root `CLAUDE.md` protects (motion limits, units), and anything a vision file names as a non-goal.

## 5. Present the candidates

List them in chat, one line each: title, kind, what it makes cheaper, risk level.

Then, in PowerShell, write `$env:TEMP\architecture-review-<yyyyMMdd-HHmmss>.html` following [HTML-REPORT.md](HTML-REPORT.md), open it with `Start-Process`, and give the absolute path. The report shows where modules and seams sit before and after. Member lists and signatures wait for step 6.

Ask: "Which of these would you like to explore?"

## 6. Question the user about the chosen candidate

Ask one question at a time, each with your recommended answer: which layer owns the module, what sits behind each seam and for which reason, which tests carry over, what the interface's members are. Do not ask what the code can answer; read the code. Use the `grilling` skill of the `mattpocock-skills` plugin when it is installed.

- A candidate rejected for a reason a later run would need: offer to record it with the `record-knowledge` skill.
- If the user asks for alternatives, have one sub-agent sketch two other interfaces and compare all three on depth, locality and seam placement.
- A domain term the module needs that `CONTEXT.md` lacks goes into the proposal as a "Done when" item, to be written in the implementing change.

## 7. Propose the work

- **The scope was an issue and the change is Low or Medium:** propose it as refactoring commits that come before that issue's behavior commits. Once the user agrees, add it to that issue's description.
- **Otherwise:** propose a new issue in the form **Linear issues** in the root `CLAUDE.md` requires. Search Linear for an existing issue first. Suggest a project, labels and an estimate with reasons, and create the issue only once the user agrees.

Either way, state the agreed interface, the layer that owns it, the commit order, the risk level, and a "Done when" a build or a test can check: a type no longer exists, the tests name only the new interface. When the change removes the last violation of a direction rule, "Done when" includes the `Disallowed` line in `config.nsdepcop` that keeps it out, as ADR 0016 prescribes.

---

Adapted from the `improve-codebase-architecture` and `codebase-design` skills of the `mattpocock-skills` plugin, which look at depth only.
