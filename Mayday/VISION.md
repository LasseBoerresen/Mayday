# Vision: Mayday

> Draft written by Claude from the owner's words, for the owner to edit. Only the owner changes this file.

Mayday is the owner's hexapod. What the robots share, the project's principles and the project-wide gaps are in the [project vision](../VISION.md).

Last reviewed: 2026-12-04

## Purpose

Ranked. The first wins a conflict, but look for a tradeoff that serves both.

1. **A living robot creature** that some day lives in the owner's home like a pet: it roams, explores, seeks the company of people, rests and recharges, and looks and moves organically.
2. **The owner's playground and portfolio**: a complete legged robot built from the ground up, using robotics, machine learning, agentic development, and C# with C++ interop.

## Stakeholders

- **The owner**, who builds it for the joy of it and as a portfolio piece.
- **The owner's future children**, who will play with it and be proud of it.

## Outcomes

### Lives in the home like a pet

Mayday moves around the home on its own, with no cable, explores, seeks out people or keeps to itself, and returns to its nest to rest and recharge.

### Moves organically

Its movement looks like an animal's, not a machine's. Organic motion is defined mathematically by minimum-jerk trajectories, which human limb movement follows: every movement starts and ends at rest, with acceleration rising and falling smoothly, so motor torque never jumps.

### Uses little energy

Mayday wastes as little energy as it can, starting with standing still. Its legs are designed to rest with the femur straight up and the tibia straight down, so the body's weight puts no torque on the joints and holding the pose draws close to no current.

### Senses its surroundings

Mayday knows enough about the world to choose where to go: what is around it, where sounds come from, which way is up, and when its feet or belly touch something.

### Can be remote controlled

Besides acting on its own, Mayday can be driven by a person, for example with a gamepad or a keyboard. Remote control and autonomy are separate modes: only one is active at a time.

### Is safe around people

Mayday never hurts the people around it, children included, and never damages itself. Anyone can stop it at once in an obvious way, such as a physical switch.

## Direction

How the outcomes are expected to be reached. These are directions, not designs.

- **Control grows from simple to learned.** Simple kinematics and behaviors come first. Learned control is the expected way to organic movement and autonomy, and is also pursued out of curiosity. Each step should leave room for the next one to replace it.
- **Behavior grows from manual to autonomous**: from commanded postures, to roaming and finding the nest, to seeking or avoiding company. Remote control stays available alongside autonomy.

## Non-goals

- Hard-coded movement as the end state. It is a step on the way.

## Current gaps

Mayday's problems in focus now, roughly most urgent first. Project-wide gaps are in the [project vision](../VISION.md#current-gaps). Remove a gap when it is closed.

1. **Mayday cannot step or walk**, so it cannot explore. It can sway its body in six degrees of freedom. Blocks [Lives in the home like a pet](#lives-in-the-home-like-a-pet).
2. **Mayday senses nothing but its own joints**, so even walking, it could not choose where to go. Blocks [Senses its surroundings](#senses-its-surroundings).
3. **Mayday is tethered** to the owner's PC by a USB cable, with no onboard computer, battery or charging. Blocks [Lives in the home like a pet](#lives-in-the-home-like-a-pet).
