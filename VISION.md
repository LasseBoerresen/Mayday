# Vision: the Mayday project

> Draft written by Claude from the owner's words, for the owner to edit. Only the owner changes this file.

This file covers what the two robots share and how the project is run. Each robot has its own vision: [Mayday](Mayday/VISION.md) and [Ellie](Ellie/VISION.md).

Last reviewed: 2026-12-04

## Purpose

Ranked. The first wins a conflict, but look for a tradeoff that serves both.

1. **Two robot creatures that live in a home like pets.** They roam, explore, seek company, rest and recharge, and move organically. Mayday is a hexapod; Ellie is a much simpler four-wheel-drive platform with articulated steering.
2. **The owner's playground and portfolio.** Robotics, machine learning, agentic development, and building a complete working project. Two learning goals mirror the owner's job: building one core library that serves diverging projects, and, as in the owner's 3D reconstruction work, building a SLAM engine (simultaneous localization and mapping), so a robot can map the home and know where it is in it.

## Stakeholders

- **The owner**, a robotics engineer and the only developer. Builds complete robots in free time for the joy of it, and as a portfolio for a career in software and robotics.
- **Children**: the owner's future children for Mayday, and other people's children for Ellie.

## Outcomes

Long-term outcomes for the shared code and the way the project is built. The robots' own outcomes are in their files.

### Changes are fast and safe

The owner and agents change the robots quickly without breaking them. The agent setup, automated tests and the gate catch a mistake before it reaches the robot or the owner's review.

### The core library is clean

Shared abstractions are simple, do not leak, and fit both robots. Implementations are no more complicated than the problem, and take performance into account where it matters, such as control loops.

### The hardware is in the repo

The mechanical and electronic design of each robot is version controlled next to its software, in a form agents can read.

### Robots can be tested without the robot

Changes can be tried on a model of each robot before the physical one, so most work is neither risky nor slow.

## Principles

- **Grow in small steps.** Start each capability with the simplest version that works, and replace it with a more advanced one when it is needed.
- **Leave room for the next step, do not build it.** A seam (an interface where one strategy can replace another) that the task does not strictly need is allowed when the feature is hard to test without it, or when a planned strategy will replace the current one. Planned means listed in a vision file or in a Linear issue the owner has accepted. Otherwise, build only what the task needs.
- **Share what is shared.** Move code into the shared core only when both robots use it, or a planned strategy for both needs it.
- **Ellie may leave the shared core.** If Ellie moves to another toolchain, keeping a similar core design is a good outcome, not a failure.
- **Each file decides within its scope.** A robot's vision decides for that robot's code, and this file decides for the shared code. A conflict between them goes to the owner. A vision file wins over planned work described in a README.

## Non-goals

- Speculative interfaces for capabilities no vision file or Linear issue plans.
- Sharing code between the robots for its own sake.

## Current gaps

The project-wide problems in focus now, roughly most urgent first. Each robot's own gaps are in its file: [Mayday](Mayday/VISION.md#current-gaps), [Ellie](Ellie/VISION.md#current-gaps). Work is not limited to the top one, and which gap across files comes first is decided in Linear. Remove a gap when it is closed.

1. **The agent setup, automated tests and CI/CD have gaps**, which slows feature work and makes the system less robust over time. Blocks [Changes are fast and safe](#changes-are-fast-and-safe).
2. **The architecture, code quality and performance fall short.** Abstractions leak and implementations are more complicated than needed, which turns into tangled code over time. Blocks [The core library is clean](#the-core-library-is-clean).
3. **Only the software is in the repo**, so the hardware design is not version controlled and agents cannot see it. Blocks [The hardware is in the repo](#the-hardware-is-in-the-repo).
4. **There is no simulation of the robots**, so everything runs on the physical robot, which is risky and slow. Blocks [Robots can be tested without the robot](#robots-can-be-tested-without-the-robot).

## How this file is used

- **Horizons:** outcomes here are the long term; Linear projects are the medium term and name the outcome they serve; Linear issues are the short term.
- **Changing the vision:** the owner changes a vision file in a pull request that changes nothing else. Update it when a gap closes, an outcome is reached, or a discovery shows the vision needs refining.
