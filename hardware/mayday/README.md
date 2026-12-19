# Mayday hardware

## Responsibility

The physical build of Mayday, the hexapod: what it is made of, how it is wired and powered, and its **hardware revisions** (see [CONTEXT.md](../../CONTEXT.md)). The mechanical design is edited in Fusion 360; this folder holds what software and readers use ([ADR 0020](../../docs/adr/0020-fusion-is-the-cad-source-the-repository-holds-exports.md)).

## Revisions

This document describes only the revision that is built now: **A**, a 12 V 5 A supply on a tether with one power feed.

- **Earlier revisions** are read from git: each built revision's commit is tagged `mayday-hw-<letter>` and has a matching Fusion milestone. Revision A predates this rule; it gets `mayday-hw-A` on the commit that merges this document.
- **Planned revisions** live in Linear, in the initiative [Mayday lives untethered in the home](https://linear.app/mayday-robot/initiative/mayday-lives-untethered-in-the-home-7870ad295ecc). The next one, B, is designed in [MAY-124](https://linear.app/mayday-robot/issue/MAY-124). When a revision is built, its parts, wiring and power budget replace the ones here.

## Bill of materials (revision A)

| Part | Count | Role |
|---|---|---|
| Robotis Dynamixel XL430-W250-T | 18 | Joint actuators, three per leg, TTL bus |
| Robotis U2D2 | 1 | USB to Dynamixel TTL bus, to the host PC |
| Robotis SMPS2Dynamixel | 1 | Feeds supply power into the bus |
| Robotis Dynamixel AX/MX 3-pin bus hub | 1 | Splits the bus to the legs |
| 12 V 5 A switching supply | 1 | Only power source |

## Wiring (revision A)

The host PC drives the bus through the U2D2. All 18 servos share one power feed through the SMPS2Dynamixel.

```mermaid
flowchart LR
  PC["Host PC"] -->|USB| U2D2
  PSU["12 V 5 A supply"] -->|barrel jack| SMPS["SMPS2Dynamixel"]
  U2D2 -.data.-> SMPS
  SMPS --> Hub["3-pin bus hub"]
  Hub --> Legs["6 legs × 3 XL430"]
```

## Power budget

| Load | Current at 12 V | Source |
|---|---|---|
| One XL430 at stall | 1.4 A | [Robotis e-Manual](https://emanual.robotis.com/docs/en/dxl/x/xl430-w250/) |
| 18 XL430 at stall | ~25 A | 18 × 1.4 A |
| 18 XL430 at standby, torque off | ~0.94 A (~11 W) | 18 × 52 mA |
| Average while walking | Not measured | Planned: [MAY-125](https://linear.app/mayday-robot/issue/MAY-125) |

Revision A's 5 A supply is far below the stall total. Servos reset on large, fast moves when their speed was not limited; a voltage drop is the suspected cause, not yet measured. [`JointLimits`](../../Mayday/Mayday/Domain/JointLimits.cs) limits Mayday's joint speed to 1 rev/s, the actuators' own top speed, to be lowered if resets return. XL430s report `PresentInputVoltage` but no current, so the current is measured outside them.

## Invariants

- Supply voltage stays within the XL430's 6.5–12.0 V operating range; 11.1 V is recommended.
- No single connector, hub or cable is asked for more than its rating.

## Exports

Geometry exported from Fusion (STEP, STL) will live in `exports/`, stored with Git LFS, each commit naming its Fusion version. None exported yet.

## Related ADRs

[0020](../../docs/adr/0020-fusion-is-the-cad-source-the-repository-holds-exports.md), [0021](../../docs/adr/0021-the-csharp-structure-stays-the-kinematic-source.md)

## Related Findings

[Onboard charger and BMS candidates](../../knowledge/findings/onboard-charger-and-bms-candidates.md)

## Related Root Causes

[Rear femur hits the body](../../knowledge/root-causes/rear-femur-hits-body.md)
