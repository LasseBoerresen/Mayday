using System.Collections.Concurrent;
using Generic.Terminals;
using LanguageExt;

namespace MaydayTests.Integration.Behaviors.Base;

/// <summary>A keyboard whose keys the test presses, from any thread.</summary>
internal sealed class TestKeyboard(params ConsoleKey[] pressed) : Keyboard
{
    readonly ConcurrentQueue<ConsoleKey> _pressed = new(pressed);
    int _timesReadEmpty;

    internal void Press(params ConsoleKey[] keys)
    {
        foreach (var key in keys)
            _pressed.Enqueue(key);
    }

    /// <summary>How often a read found no key: once per renewal of a behavior that reads every key pressed.</summary>
    internal int TimesReadEmpty => Volatile.Read(ref _timesReadEmpty);

    public Option<ConsoleKey> ReadKey()
    {
        if (_pressed.TryDequeue(out var key))
            return key;

        Interlocked.Increment(ref _timesReadEmpty);
        return Option<ConsoleKey>.None;
    }
}
