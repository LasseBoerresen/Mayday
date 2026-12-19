# Designs

Design documents for planned changes: the problem, the chosen approach, what was weighed and how it will be tested.
A design describes what is planned. The decision it leads to is recorded in an [ADR](../adr/README.md), and current
behavior is described in the affected component README once the change is built.

| Design | Issue | Status |
|---|---|---|
| [The authoring session waits for each PR review and fixes the main findings](may-84-review-loop.md) | [MAY-84](https://linear.app/mayday-robot/issue/MAY-84) | Implemented (ADR 0014) |
| [PR descriptions give a current summary with a risk level and the test changes](may-72-pr-risk-levels.md) | [MAY-72: Need: Pr descriptions are more concise, hierarchical and has a risk level](https://linear.app/mayday-robot/issue/MAY-72/need-pr-descriptions-are-more-concise-hierarchical-and-has-a-risk) | Implemented (ADR 0015) |
| [Mayday has Ellie's project structure, with namespace rules checked on every build](may-59-project-structure.md) | [MAY-59: Mayday and Ellie have a cleaner project structure before continuing features.](https://linear.app/mayday-robot/issue/MAY-59/mayday-and-ellie-have-a-cleaner-project-structure-before-continuing) | Implemented ([ADR 0016](../adr/0016-projects-are-deployment-units-and-namespaces-are-checked.md)) |
| [Mayday tilts its thorax in place within a reach budget its legs can reach](may-111-thorax-tilt.md) | [MAY-111: Need: Mayday tilts its thorax in place within a limit its legs can reach](https://linear.app/mayday-robot/issue/MAY-111/need-mayday-tilts-its-thorax-in-place-within-a-limit-its-legs-can) | Implemented |
| [No change lowers C# coverage or leaves the C# it changes uncovered](may-60-coverage-ratchet.md) | [MAY-60: Need: no change lowers C# coverage or leaves the C# it changes uncovered](https://linear.app/mayday-robot/issue/MAY-60) | Approved |
| [Mayday walks at the commanded twist by reactive, statically stable stepping](may-121-reactive-stepping.md) | [MAY-121: Need: Mayday walks at the commanded twist with statically stable stepping](https://linear.app/mayday-robot/issue/MAY-121/need-mayday-walks-at-the-commanded-twist-with-statically-stable) | In Review |
| [Mayday runs untethered on Linux and charges on its nest (brainstorm brief)](untethered-electronics.md) | [Initiative: Mayday lives untethered in the home](https://linear.app/mayday-robot/initiative/mayday-lives-untethered-in-the-home-7870ad295ecc) | Brainstorm; decisions go to the projects' ADR issues |
