# Mayday

Mayday is the software for two robot creatures meant to live in a home like pets, moving organically, exploring, seeking company and recharging: **Mayday**, the owner's hexapod, and **Ellie**, a much simpler four-wheel-drive platform with articulated steering, planned as a robust and affordable maker kit for children. Both grow in small steps, from simple kinematics and behaviors toward learned control and autonomy. Where it does not cost the creatures, the project is also the owner's playground for robotics, machine learning, agentic development and C# with C++ interop. The code covers behavior, motion planning, kinematics, robot structures, actuator control and hardware communication, with reliable abstractions over the physical world, testable behavior, and hardware and algorithms that can be swapped independently.

## Vision

The [project vision](VISION.md), [Mayday's](Mayday/VISION.md) and [Ellie's](Ellie/VISION.md) say what every change works toward. Read the ones a task touches before proposing or planning it. A vision file wins over planned work described in a README; a conflict between the robot files and the project file goes to the user. Only the user changes a vision file, in a pull request that changes nothing else.

- **Purposes, ranked:** 1. robot creatures that live in a home like pets; 2. the owner's playground and portfolio. The first wins, but look for a tradeoff that serves both.
- **Mayday:** a hexapod pet that roams the home, explores, seeks or avoids company, and returns to its nest to rest and recharge. It looks and moves organically, senses its surroundings, uses little energy and is safe around people, children included. For the owner it is also a complete legged robot built from the ground up.
- **Ellie:** lives in the home like a pet, is safe for children, is a simple and affordable maker kit that can be sold. Prefers existing tools and may leave the shared core.
- **Shared:** changes are fast and safe, the core library is clean, the hardware design is in the repo, robots can be tested without the robot.
- **Direction:** grow in small steps, from simple to learned control and from manual to autonomous behavior. Both robots keep remote control (gamepad or keyboard) alongside autonomy.
- **Seams:** build what the task needs. Add a seam beyond that only when the feature is hard to test without it, or when a strategy planned in a vision file or an owner-accepted Linear issue will replace the current one.
- **Current gaps** are listed, most urgent first, in each vision file that has them.

## How to make decisions

Mayday and Ellie are long-lived hobby projects and the owner's playground. Their code and designs are works in progress, not finished products. Existing implementation is a starting point, not a constraint: change, simplify or replace it when that better serves the task and the vision. Preserve behavior the task does not intend to change.

Make technical decisions yourself. Investigate the relevant code and evidence, choose a proportionate approach, and weigh consequential tradeoffs. Recommend what to work on next when asked, based on the vision, current gaps and what is known about the robots.

Ask the owner when a meaningful decision depends on their preferences or personal priorities, an unclear intended behavior, missing observations of the physical robot, or a conflict in the vision. Otherwise, make reasonable assumptions, state the important ones, and proceed. Report what was verified on the robot separately from what was inferred or tested without it.

Build the simplest solution that meets the current need, leaning toward elegance in design, interfaces and dependency rules. Grow reliability through use and manual testing: investigate real failures, fix their causes, and add proportionate tests or safeguards. Avoid speculative defensive checks and recovery machinery without a concrete reason.

Safety is not a primary concern for these small, slow robots. Consider the practical cost of damage, particularly to electronics, but do not block experimentation or build elaborate safeguards against hypothetical risks. Follow a robot's vision for its stated safety outcomes.

Projects with special rules have their own `CLAUDE.md` (`TestSupport`, `Dynamixel`, `RobotDomain`, `Mayday`, `Ellie`), which loads when you work there. Every project has a `README.md` describing its responsibility, dependencies and invariants: **read it before changing that project.**

## Solution layout

`Mayday.sln`; projects target `net10.0` with nullable reference types and implicit usings.

| Project | Role |
|---|---|
| `RobotDomain` | Shared foundation: geometry, links, joints, structures, motion, behavior, timing. |
| `Dynamixel` | Actuator adapter, register/unit conversions, driver, communication bus. |
| `Mayday\Mayday` | Mayday's hexapod structure, legs, postures, joint limits, kinematics and motion planning (`Domain`), behavior controllers (`Behaviors`), persistence such as leg posture-by-position maps (`DataAccess`), robot assembly and factories (`Robots`), and the executable and composition root. **Starts real hardware.** |
| `Generic` | Shared utilities and terminal abstractions; independent of robot layers. |
| `GenericTests`, `RobotDomainTests`, `DynamixelTests`, `Mayday\MaydayTests`, `TestSupportTests`, `Ellie\EllieMainTests` | One xUnit project per production project (`Unit`, `Integration`), each listed in `scripts\test-projects.ps1` and run by the gate. |
| `TestSupport` | Shared test infrastructure for every test project: tier attributes, test configuration and user secrets, shared assertions and test doubles; the shared test props and test conventions. |
| `Ellie\EllieMain` | Ellie structure, behavior, planning, composition and executable. **Starts real hardware.** |

## Commands

```powershell
dotnet build Mayday.sln
dotnet test GenericTests\GenericTests.csproj
dotnet test RobotDomainTests\RobotDomainTests.csproj
dotnet test DynamixelTests\DynamixelTests.csproj
dotnet test Mayday\MaydayTests\MaydayTests.csproj
dotnet test TestSupportTests\TestSupportTests.csproj
dotnet test Ellie\EllieMainTests\EllieMainTests.csproj
```

Run the smallest relevant test project first. Several projects set `TreatWarningsAsErrors`: fix warnings at their cause.

### Local gate

`scripts\gate.ps1` is the gate: a build, the tests not marked `[Quarantine]`, physical (`Tier=Physical`) or manual (`Tier=Manual`), and the Pester tests of the scripts themselves (needs Pester 5+: `Install-Module Pester -MinimumVersion 5.0 -Scope CurrentUser`). Without `-Physical` it forces the robot to not clear-to-move and never drives it, even when the user secrets say it is clear to move. With `-Physical` it reads the flag and drives the robot (below). Manual tests are always run by hand. It remembers a pass for an unchanged working tree, so repeat runs are free. Each run records its step, test-project (turn-end gate only) and slow-test (0.1 s or more) times in `<git common dir>/gate-timings` and prints the path of `dashboard.html` there, which charts them over time. It is enforced automatically, as two gates:

- The **turn-end gate**: a Claude Code `Stop` hook (`scripts\claude-stop-gate.ps1`) runs it in Debug at the end of every turn and blocks you from finishing a turn while it fails. When only C# or documentation changed since all script tests last passed, it runs only the script tests that read those ([ADR 0024](docs/adr/0024-turn-end-gate-skips-unaffected-script-tests.md)); add a new script test that does to `$ScriptTestsReadingSources` in `scripts\gate.ps1`. Fix the failure it reports; do not work around the hook.
- The **pre-push gate**: a `pre-push` hook (`.githooks`, `scripts\pre-push.ps1`) runs it in Release with `-Physical` for any push that changes more than documentation ([ADR 0011](docs/adr/0011-pre-push-gate-drives-the-robot.md)). That gate **drives the robot**: it fails unless the robot is clear to move and connected, then runs every test except `Tier=Manual`, each physical test method in its own process. It fails on any skipped test, on a quarantined test that passes, and when the branch quarantines or skips a test that exists on `master` (a new test may be quarantined only with a `MAY-` issue in its reason). It also collects C# coverage from every run that is not quarantined and enforces the coverage ratchet against the merge-base with `origin/master` ([ADR 0018](docs/adr/0018-coverage-ratchet-against-the-merge-base.md)): it fails on a changed C# line no run covers, on an unchanged line the merge-base's hardware-free tests covered and the branch's do not, on a line no longer coverable, on a changed project no test run measures, and on a `coverlet.collector` version change made together with other changes. Files in `coverage-exemptions.txt` are skipped. When the merge-base cannot be measured, it warns and checks only the changed lines and projects. Its summary lists each violation as `path:line` with its kind, and the full report holds every line and the runs that covered it. Moved code counts as changed: to move uncovered code, first add its tests in a `test:` commit. A documentation-only push runs nothing. A push whose branch changes a `VISION.md` together with any other file fails. After cloning, run `git config core.hooksPath .githooks` once.
- **One robot, many sessions:** the pre-push gate holds a robot lock shared by every worktree while it opens the robot's port ([ADR 0023](docs/adr/0023-sessions-share-the-robot-through-a-lock.md)). A push that finds the robot busy prints the holder and waits, failing after 15 minutes; let it wait rather than diagnosing the port. `scripts\robot-status.ps1` says whether the robot is busy and who holds it. Run physical tests by hand inside `Invoke-WithRobotLock` from `scripts\robot-lock.ps1`. `scripts\gate.ps1 -Physical` takes the lock itself: never wrap it, or it waits for itself.

GitHub Actions (`.github\workflows\ci.yml`) is manual-only (`workflow_dispatch`) and is not a required check; the user merges pull requests.

A separate, local Claude Code session reviews each pull request and posts a comment (`scripts\review-pr.ps1`, [ADR 0010](docs/adr/0010-local-claude-review-of-every-pull-request.md)). It is advisory, not a merge gate, but follow it before asking the user to review ([ADR 0014](docs/adr/0014-authoring-session-follows-the-review.md)):

- After `gh pr create` and after each `git push` that succeeds, run `scripts\review-pr.ps1` in the background; nothing else starts it. Push as its own command, not chained after a commit or branch switch. When the task ends, its output holds the review or says why it skipped. If it failed, run it once more, then tell the user.
- While a review has Major findings and fewer than 3 reviews have run, fix every Major finding, and Minor ones that are cheap and local (a typo, a stale doc line, a wrong link), as fixup commits (see **Review fixes**), push and run the review again. After that push succeeds and before running the review, update the description with `gh pr edit --body-file`. When a round's only fixes are to the description, run `scripts\review-pr.ps1 -Force` instead of pushing; it counts toward the 3 reviews. Decline other Minor findings with a one-line reason. Dispute a Major finding you think is wrong with evidence in your reply.
- Stop after a review with no Major findings, or after 3 reviews. Fix that review's cheap Minor findings as fixups, reply once on the pull request listing each finding as fixed (with the fixup SHA) or declined (with the reason), fold the fixups and push. Then update the description with `gh pr edit --body-file` if the fold or that review's findings change what it says. Run the review once more on that push: it skips a head whose code was already reviewed, and otherwise is the last review, which you do not follow up. Then ask the user to review, naming any Major findings still open.

## Hard rules

- **Physical hardware:** `Mayday/Mayday`, `EllieMain` and tests marked `PhysicalRobotFact`/`PhysicalRobotTheory` can move a real robot. Run them only after the user confirms the robot, port and operating conditions in this conversation. The one standing exception is the pre-push gate: the operator's `MAYDAY_ROBOT_IS_CLEAR_TO_MOVE=True` in the TestSupport user secrets is their confirmation for it, so a `git push` of code may move the robot. Never set, change or work around that flag, and never `--no-verify` a push. Verify motion and driver changes with simulation, echo joints or hardware-independent tests.
- **Motion limits:** retain joint, velocity and other motion limits unless the task or evidence gives a reason to change them. Explain the reason and likely effects; classify the pull request under the existing risk rules.
- **Units:** every value that is a physical quantity has a `UnitsNet` type (`Angle`, `Length`, `RotationalSpeed`): fields, properties, parameters, return values, locals, test data. Plain numbers appear only where a value enters or leaves the typed world, converted on the spot: persisted formats (DAOs), hardware registers, `From<Unit>` factories in the style of `Angle.FromRevolutions`, the `RobotDomain` geometry constructors documented in a fixed unit (`Xyz` in metres, `Rpy` in revolutions), and the `System.Numerics` math under `RobotDomain/Geometry`. Two exceptions, each kept private inside one type, converted at its edge, with a comment saying why:
  - code known to be on a hot path, such as a loop over every grid cell or map sample;
  - a quantity UnitsNet lacks, when adding it in `RobotDomain`, plugged into UnitsNet, is out of the task's scope.
- **Focus:** keep each change to its task; leave unrelated formatting, renames and restructuring for their own change.
- **Prior decisions:** check [ADRs](docs/adr/README.md) before changing a boundary. Record a deliberate deviation in a new ADR with its tradeoffs.

## Architecture

Dependencies point inward toward stable abstractions:

```mermaid
flowchart LR
  Composition["Mayday Program.cs and Robots / EllieMain<br/>(composition roots)"] --> Behavior["Mayday Behaviors / Ellie behaviors"]
  Composition --> Adapters["Dynamixel / Mayday DataAccess"]
  Behavior --> RobotSpecific["Mayday Domain / Ellie structures"]
  RobotSpecific --> Core["RobotDomain"]
  Adapters --> Core
```

- `RobotDomain` and `Generic` stay free of robot-specific, startup and hardware-library dependencies. Mayday and Ellie share `RobotDomain` contracts and never reference each other's structure. See [architecture map](docs/architecture/README.md) and its documented exceptions.
- **Namespace directions:** inside `Mayday/Mayday`, the build fails (`NSDEPCOP01`) on a namespace dependency that `Mayday/Mayday/config.nsdepcop` denies ([ADR 0016](docs/adr/0016-projects-are-deployment-units-and-namespaces-are-checked.md)). Fix a failing build at its cause, never by loosening the config.
- **Composition roots** (`Mayday\Mayday\Program.cs`, the factories in `Mayday\Mayday\Robots`, `Ellie\EllieMain\Program.cs`) construct concrete implementations and own lifecycle resources. Pass dependencies explicitly through constructors; keep hardware initialization in composition roots.
- **Public surface:** types at a namespace root are that namespace's public API. Put implementation details in an `Internal` namespace/folder, and depend only on another namespace's root types. Place each type beside the concept it models.
- Before adding a project reference, check whether an existing abstraction already provides the dependency.

## C# conventions

Match the surrounding file: file-scoped namespaces, `_camelCase` private fields, records, primary constructors, collection expressions, `LanguageExt` options/effects and LINQ where nearby code uses them. Keep immutable collections immutable and give any mutable state one clear owner. Validate configuration and external input at boundaries and fail explicitly. Keep the domain vocabulary already used in the project.

## Testing

Choose tests that provide useful confidence in the behavior being changed. For behavior changes, make a relevant test fail against the old behavior and pass with the implementation. Use outside-in tests when they help establish the behavior; add focused unit tests where they provide useful coverage. Test infrastructure changes too, with depth proportionate to the change.

Tests record behavior, but they do not make every existing decision permanent. When the task calls for a behavior change, update or replace the affected expectations as needed; do not weaken tests merely to make them pass. Preserve tests of behavior that should remain unchanged. List every test change and its reason in the pull request so the owner can review the changed contract. A separate confirmation before changing an expectation is not required when the requested outcome already calls for it.

For refactoring, preserve behavior and rely on the existing tests, adding coverage where it is needed to establish confidence.

Scripts, hooks, CI configuration and other infrastructure code are code: they get tests too (Pester under `scripts\Tests` for PowerShell), by the same rules. Without a second ledger of their behavior they drift unnoticed, and everything else depends on them.

Details on test conventions are in `TestSupport/CLAUDE.md`, which each test project's `CLAUDE.md` imports.

## Documentation

- Public methods get XML docs covering behavior, contracts and side effects. Interfaces and significant classes explain their purpose and role.
- **Preserve the abstraction:** XML docs on interfaces, public methods, and classes describe the contract a caller relies on (what, preconditions, results, side effects) and stay true when the implementation is swapped. Implementation notes (algorithm, numeric precision, library choice, why this approach) live as comments inside the method or class body, beside the code they explain.
- Update the project `README.md` when responsibilities, APIs, boundaries or invariants change, and update diagrams with the behavior they show. Describe current behavior as current and planned behavior as planned.
- Use fenced Mermaid for diagrams; link an existing diagram instead of duplicating it.

## Repository knowledge

[knowledge/INDEX.md](knowledge/INDEX.md) maps ADRs, findings, root causes, lessons, pitfalls, failed attempts and task summaries.

- **Before non-trivial work:** read the index and the records relevant to the affected area. Name the records you relied on (or say none apply) when proposing the change.
- **After a real discovery, decision, diagnosed failure, abandoned approach or significant completed task:** use the `record-knowledge` skill. It proposes records and waits for approval before writing them.

## Linear issues

Issues live in the Linear team **Mayday** (`MAY`).

- **Title:** a need, phrased as what is true when the issue is done, as a behavior a test could check: `Need: Mayday has analytical inverse kinematics with sub-mm accuracy`, not `Replace posture-map lookup with IK`.
- **Description:** first a `**Vision:**` line linking the [vision](VISION.md) outcome the issue serves (a heading link on `master`, such as `https://github.com/LasseBoerresen/Mayday/blob/master/Mayday/VISION.md#moves-organically`), or, once the user approves it, `drifts from <outcome link>: <reason>` or `none (<reason>)` as for pull requests, then `## Problem` with the evidence found, `## Goal`, and `## Done when` as Given/When/Then acceptance criteria. Link related issues.
- **Vision fit:** before starting or creating an issue, check how it fits the vision, and add the `**Vision:**` line if it is missing. Ask the user before planning when no outcome fits, or when the issue conflicts with a non-goal or a higher-ranked purpose. An issue you filed yourself in this session does not count as planned for the seam rule in **Vision** ([ADR 0017](docs/adr/0017-work-names-the-vision-outcome-it-serves.md)).
- **Project, labels, estimate:** when creating an issue, suggest a fitting existing project, labels (`Bug`, `Feature`, `Improvement`) and an estimate in points (1, 2, 4, 8 or 16; Linear rounds any other value) to the user, with a reason for each, and set them only once the user agrees.
- **Referring to issues and projects:** in messages to the user, PR descriptions and comments, give every Linear issue or project as a real link with its ID and title inline, never a bare ID or name: `[MAY-81: Need: Mayday physical tests release the robot's port…](https://linear.app/mayday-robot/issue/MAY-81)`, `[P-MAY-9: A good starting setup for Claude](<project url>)`. Take the URL and title from Linear, not from memory.

## Pull requests

The user approves a pull request from its description, the Commits tab and the review, and reads as deep as the risk level says. Write the full description at `gh pr create`: write the body to a file without a BOM (in Windows PowerShell, `[IO.File]::WriteAllText($path, $text, [Text.UTF8Encoding]::new($false))`) and pass it with `--body-file`. After every later push that succeeds, update it the same way with `gh pr edit` before running the review. Its parts, in this order:

1. Top block, at most 5 source lines: `Fixes <issue link>` (or `Part of <issue link>` when the PR does not finish the issue), then `**Risk:** <level> (<criteria matched>)`, then `**Vision:**` with the link to the vision outcome served, on `master` as for issues so it survives the branch's deletion (or `drifts from <outcome link>: <reason>` when the PR knowingly goes against the vision, or `none (<reason>)` for a PR that serves no outcome, such as a chore), then the outcome in one sentence. A knowing drift also gets a `> [!WARNING]` alert right after the top block, not counted in its 5 lines. The user reads it at every level.
2. `## Design, before and after`, only when the PR changes the design: fenced Mermaid diagrams, each under a `Before:` or `After:` label, showing only the types or scripts the change touches. The user reads it at every level. Leave the section out when neither case applies, and leave out "before" for a new design that had none:
   - class diagrams, when the PR adds, removes or moves a production type, or changes a dependency between types;
   - sequence diagrams, when it changes the order of calls between types or scripts, or who makes them.
3. `## Test changes`: one line per test added, changed, quarantined, skipped or removed: its name, what changed in plain words and why; or `No tests changed.` The user reads it from Medium up.
4. `## Verification`: what ran (the gate in Debug, manual runs, behavior observed on the robot or the echo model) and what was not run. The user reads it from Medium up.
5. `<details><summary>Details</summary>`: problem, rationale, knowledge relied on. The user reads it, with the commit bodies, from High up.

Do not list the commits. The risk level is the highest one whose criterion the PR matches; name the matched criteria:

- **Critical** (the user reads everything, including the code): weakens a test of behavior that stays; loosens a joint, velocity or motion limit (removing a clamp included); loosens the gate, a hook, the quarantine ratchet, the reviewer prompt or its tools, the clear-to-move handling, or the permissions in `.claude/settings.json`; loosens a `config.nsdepcop`; removes or weakens the `[ExcludeFromCodeCoverage]` ban in `Directory.Build.targets` or `BannedSymbols.txt`; loosens `coverage.runsettings`; adds an entry to `coverage-exemptions.txt`; moves pre-push from enforcing coverage back to report only; changes the `coverlet.collector` version, because it makes the merge-base's coverage incomparable; loosens a rule in `CLAUDE.md` or an accepted ADR; removes a purpose, outcome or non-goal from a vision file. A Critical PR holds the critical change and what belongs with it, and nothing unrelated.
- **High** (the user reads to the details and commit bodies): changes a need (an issue's stated outcome, or a vision file) or a main assumption (one the design rests on, such as how a robot is driven or what a test tier means); knowingly drifts from the vision; changes the architecture (dependency direction, project boundaries, `RobotDomain` root types); adds a project reference or package; changes a persisted data format; adds or changes a rule in `CLAUDE.md` or an ADR without loosening one; changes an existing test's expectation without weakening it; removes tests together with the production behavior they cover.
- **Medium** (the user reads the top block and the sections): changes behavior, adds tests, renames or moves a test without changing what it asserts, or any other code change.
- **Low** (the user reads the top block and any design diagrams): documentation only, only `chore:` commits, or a refactoring that leaves every test untouched.

A test is weakened when, after the change, it passes in more cases, runs less often or no longer runs: a test method, file or theory row deleted; `[Fact]` removed; a tolerance widened; an assertion replaced by a weaker one (`NotNull` for `Equal`); `[Quarantine]` or `Skip` added; the test moved to a tier or project that runs less often (`Tier=Manual`, a project outside the gate); a shared test helper weakened. Tests are every test the gate runs. A new test that arrives with `[Quarantine]` and a `MAY-` issue counts as added, not weakened.

## Commits

Commit each intent as soon as it is complete and its tests pass, without waiting to be asked. Work on a feature branch, push it and open a pull request when the work is complete; the user reviews, approves and merges. Stage only the files for this commit's intent, so each commit holds **one intent**: its subject needs no "and".

- **Order:** refactoring commits come before, and separate from, the behavior commits they enable.
- **Together:** a behavior change ships with its tests, XML docs, README updates and the ADR that records its decision. Use `test:` only for tests added to existing behavior.
- **Apart:** findings, root causes, lessons, pitfalls, failed attempts and task summaries get their own `docs:` commit, because they outlive the code: reverting the change keeps the record.
- **Merge style:** pull requests are merged by rebase only (the `master gate` ruleset allows nothing else and requires linear history), so these separate commits survive in history.
- **Linear branches:** keep a feature branch free of merge commits. To bring it up to date with `master` or resolve conflicts, rebase it onto `origin/master` and push with `--force-with-lease`; never merge `master` into it. Force-push only your own feature branch, never `master`.
- **Review fixes:** a fix to a commit not yet on `master` (a review finding, an oversight) is not a new intent. Commit it with `git commit --fixup=<sha>` of the commit it corrects, so review replies can cite it. A fix that makes the corrected commit's `Verification:` untrue or incomplete outgrows its message. When a fix outgrows the corrected commit's message, reword it in the same step: commit the fix with `git commit -m "amend! <subject of the corrected commit>" -m "<its new full message>"` (add `--allow-empty` for a message-only change). Once the review is satisfied and before asking the user to merge, fold the fixups in with `git -c sequence.editor=true rebase -i --autosquash origin/master`, which works in PowerShell and bash and opens no editor. Then push with `--force-with-lease`. A fix to something already on `master` is its own `fix:` commit.

Subject: `<type>: <imperative summary>`, at most 72 characters, type one of `feat`, `fix`, `refactor`, `test`, `docs`, `chore`.

Body, for every type except `chore`: `Problem:`, `Rationale:` (why this approach over the obvious alternative), `Impact:` (say "No behavioral change." when true), `Verification:` (how this commit's intent was shown to work, true of this commit and not of the branch: for a behavior change, the test that fails against the old behavior and passes with the new; for a refactoring, the existing tests that prove behavior was preserved; for a `test:` commit on existing behavior, the new test and how it was shown able to fail; for documentation, "Not run: documentation only."). Separate fields with a blank line and add the attribution trailer last.

An unfolded `fixup!` or `amend!` commit (see **Review fixes**) is exempt from this subject and body format: git writes its subject, and folding drops it. Only the folded commits must meet the format.

```text
refactor: keep implementation notes out of the Q.Rotate contract

Problem: The Q.Rotate XML doc described how it computes (vector transform,
float precision), which leaks implementation into the public contract.

Rationale: The doc states the contract only; the how stays as inline comments
next to the code, which is where a maintainer needs it.

Impact: No behavioral change.

Verification: The existing Q.Rotate tests pass unchanged; only XML docs
changed.

Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>
```
