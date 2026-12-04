# Vision: Ellie

> Draft written by Claude from the owner's words, for the owner to edit. Only the owner changes this file. Sections marked *Owner to write* have no source yet.

Ellie is a much simpler robot creature than Mayday: a four-wheel-drive platform with articulated steering. What the robots share, the project's principles and the current gaps are in the [project vision](../VISION.md).

Last reviewed: 2026-12-04

## Purpose

Ranked. The first wins a conflict, but look for a tradeoff that serves both.

1. **A living robot creature for children**, which lives in a home like a pet: it roams, explores, seeks company, rests and recharges.
2. **A small business**: Ellie's design and software sold online as a maker kit, either printed by the buyer or printed by the owner for an extra price.
3. **The owner's playground**: fun to build, and a chance to learn another toolchain, such as Rust or Zig.

## Stakeholders

- **Children**, the owner's and other people's, who play with Ellie.
- **Makers and parents**, who buy, print and build the kit.
- **The owner**, who runs the business and learns from building it.

## Outcomes

### Lives in the home like a pet

Ellie moves around the home on its own, explores, seeks company and returns to rest and recharge.

### Can be remote controlled

Besides acting on its own, Ellie can be driven by a person, for example with a gamepad or a keyboard. Remote control and autonomy are separate modes: only one is active at a time.

### Is safe for children

Ellie cannot hurt a child, and keeps working when a child handles it roughly. Anyone, a child included, can stop it at once in an obvious way, such as a physical switch.

### Is simple and affordable to build

A maker can print and assemble the kit from common parts, at a price parents will pay.

### Can be sold

The design, software and instructions are complete enough to sell as a kit.

## Direction

- **Prefer existing tools and libraries** over building from scratch, because Ellie is commercial. If another toolchain serves Ellie better, Ellie may move to it.
- **Leaving the shared core is accepted.** If Ellie moves to another toolchain, it keeps a similar core design rather than the shared code.

## Non-goals

*Owner to write.*

## Current gaps

Not written yet: Ellie is at an early stage. Project-wide gaps are in the [project vision](../VISION.md#current-gaps).
