using Mayday.Domain.MotionPlanning;

namespace Mayday.Behaviors.Internal;

/// <summary>What one press of a key does to the motion driven by keyboard.</summary>
/// <param name="Key">The key.</param>
/// <param name="Effect">What it does, in at most 7 characters, to fit on a drawn key.</param>
/// <param name="Change">The motion after the press, before it is kept within what Mayday can do.</param>
public sealed record KeyBinding(ConsoleKey Key, string Effect, Func<Motion, Motion> Change);
