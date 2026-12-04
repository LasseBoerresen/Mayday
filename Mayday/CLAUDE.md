# Mayday

Mayday is the hexapod robot. Its whole application lives in one project, `Mayday/Mayday`, with one namespace per folder. Read [README.md](README.md) and [Mayday/README.md](Mayday/README.md). [VISION.md](VISION.md) says what Mayday's changes work toward.

- `Mayday/Mayday` references only `Generic`, `RobotDomain` and `Dynamixel`. Share foundational contracts through `RobotDomain`; keep Ellie's structure out of Mayday.
- `Mayday/Mayday` is the executable: `Program.cs` opens the robot's serial adapter and starts the real robot. Never run it to verify a change; verify through `MaydayTests` (its hardware-free tests), simulation or echo joints.
- `Dynamixel` is referenced for the composition root (`Program.cs` and the factories in `Robots`). Domain and behavior code reach hardware only through interfaces wired there.
