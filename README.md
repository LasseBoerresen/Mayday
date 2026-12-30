# Mayday

Hexapod robot designed from the bottom up to look organic, with smooth curves and move organically by having motorcontrol trained using a neural network, rather than hard coded as a set of movements. Its purpose is to be. To exist and explore its surroundings.

The full vision, with Ellie, the ranked purposes and the current gaps, is in [VISION.md](VISION.md).

For architectural decisions, component ownership, historical failures, and guidance for future changes, start with the [Repository Knowledge Index](knowledge/INDEX.md) and [agent workflow](CLAUDE.md).

The [architecture map](docs/architecture/README.md) includes an editable dependency diagram and guidance for documenting class and interaction relationships with diagrams.

![Mayday on display](https://github.com/LasseBoerresen/Mayday/blob/master/Media/_DSC6254.JPG)

## Architecture and Domain Model

The sofware running Mayday is custom built from first principles, at least within the robotics domain, from high level behavior and decisions design, through kinematics to low level actuator control. 

The software is grouped in 6 main layers, as detailed on the diagram below

0. Main
1. Behavior Control
2. Motion Planning
3. Mayday Robot Structure
4. Core Robot Structure
5. Dynamixel Motor Adapter

The architecture is based on clean architecture, with an emphasis on decoupling and dependency inversion, with modules only depending on more stable ones. Deepest in the core, is the basic robot structure, defining Abstract robot concepts such as joints, attachements and links and their interaction. On this, the specific Mayday Robot Structure depends, defining how to manipulate the six legs and how they are conencted, exposing information about the robot and how to interact with it. The motion planning layer defines high level movements, like move in cardinal directions, but without control of individual limbs and joints of the robot. The motion planner, is given instructions from the behavior controller, thus, the motion planner only executes movements, if ordered to do so, by the behavior controller. This is where desires and plans come from. For now, only manual behavior controllers are implemented, specifically TerminalPostureBehaviorController and BabyLegsBehaviorController. The first give manual control to very specific predefined posture from the terminal via commands such as Sitting, Wake up, Stand etc. The second, is an auto-matic kicking behavior, giving each leg a random small movement, designed to test running the robot continuously and learning how to move the body from every kick, using continuous reinforcement learning. Once the robot has learned how to move around, more autonomous behavior controllers will be introduced, such as roaming and homing and exploring and social behaviors, like seeking company or solitude. 

![Architechture and domain model](https://github.com/LasseBoerresen/Mayday/blob/master/Media/Mayday%20Architecture.jpg)

## The Code

The code itself is also following clean code priciples and is a fusion of object oriented structure with highly functional computations. The current pure C# version is a total rebuild, closely inspiered of the first python version. Both were test-driven to a high degree. 

[Demo Video](https://youtu.be/liucpPML-Sw)

## Quality gate

The gate runs locally ([ADR 0006](docs/adr/0006-run-quality-gates-locally.md)): [`scripts/gate.ps1`](scripts/README.md) builds the solution, runs each gated test project (listed in `scripts/test-projects.ps1`) without the tests marked `[Quarantine]`, and runs the Pester tests of the scripts. A Claude Code `Stop` hook runs it in Debug, never touching the robot. The `pre-push` hook (`git config core.hooksPath .githooks` once per clone) skips documentation-only pushes and runs every other push in Release with `-Physical`, which **moves Mayday** ([ADR 0011](docs/adr/0011-pre-push-gate-drives-the-robot.md)). It needs `MAYDAY_ROBOT_IS_CLEAR_TO_MOVE=True` in the TestSupport user secrets and Mayday's adapter attached, runs every test except manual ones, and fails on any skipped test, on a quarantined test that passes, and on a newly quarantined or skipped existing test. It also measures C# coverage and fails on changed C# no test covers and on a coverage drop against the merge-base with `origin/master` ([ADR 0018](docs/adr/0018-coverage-ratchet-against-the-merge-base.md)). Pull requests are reviewed and merged by the owner.

The build fails on `System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage` in any project, under any name or alias: `Directory.Build.targets` adds BannedApiAnalyzers with `BannedSymbols.txt` and makes its RS0030 an error, because the attribute would hide code from coverage. Cyclomatic (CA1502, at most 12) and cognitive (S3776, at most 10) complexity are gated in the build too, the latter with the SonarAnalyzer.CSharp package ([`quality-gates`](quality-gates/README.md)).

Every pull request gets an advisory review by a separate, local Claude Code session, posted as a PR comment ([ADR 0010](docs/adr/0010-local-claude-review-of-every-pull-request.md)). The Claude Code session that opened the pull request runs [`scripts/review-pr.ps1`](scripts/README.md) after each push and fixes the review's Major findings before asking the owner to review ([ADR 0014](docs/adr/0014-authoring-session-follows-the-review.md)); for pushes from elsewhere run it by hand. It is not a check and blocks nothing. Each PR description states a risk level that tells the owner how deep to read, and lists every test change; the review checks both ([ADR 0015](docs/adr/0015-pr-descriptions-set-a-risk-level.md)). A PR that changes the design also shows it in before and after diagrams ([ADR 0026](docs/adr/0026-pr-descriptions-show-a-changed-design-in-diagrams.md)).

[`.github/workflows/ci.yml`](.github/workflows/ci.yml) is optional and manual (`workflow_dispatch`): the same build and tests on a clean GitHub runner, plus the `quarantined` job, which runs the quarantined tests (expected to fail) and reports them without blocking, so a recovering test is noticed. Planned: coverage in the workflow, mutation testing.
