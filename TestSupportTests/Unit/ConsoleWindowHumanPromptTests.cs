using AwesomeAssertions;
using TestSupport;
using Xunit;

namespace TestSupportTests.Unit;

/// <summary>
/// Checks the side of <see cref="ConsoleWindowHumanPrompt"/> that runs in the test process, against a scripted window
/// that follows the same file protocol as the PowerShell window, so no window opens.
/// </summary>
public class ConsoleWindowHumanPromptTests
{
    static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    [Fact]
    public void GivenMessagesBetweenQuestions_WhenTellAndAsk_ThenOneWindowShowsThemInOrderAndAnswers()
    {
        // Given
        List<ScriptedWindow> windows = [];
        using var prompt = new ConsoleWindowHumanPrompt(Timeout, OpenScripted(windows, ["y", "n"]));

        // When
        prompt.Tell("Standing up.");
        var first = prompt.Ask("Is it standing?");
        prompt.Tell("Rolling to 0.01 rev.");
        prompt.Tell("Rolling to 0.02 rev.");
        var second = prompt.Ask("Did it roll?");

        // Then
        first.Should().Be("y");
        second.Should().Be("n");
        windows.Should().ContainSingle();
        windows[0].Shown.Should().Equal(
            "message: Standing up.",
            "question: Is it standing?",
            "message: Rolling to 0.01 rev.",
            "message: Rolling to 0.02 rev.",
            "question: Did it roll?");
        windows[0].HasExited.Should().BeFalse("the window stays open between questions");
    }

    [Fact]
    public void GivenWindowClosedWithoutAnswer_WhenAsk_ThenReturnsNullAndTheNextAskOpensANewWindow()
    {
        // Given
        List<ScriptedWindow> windows = [];
        using var prompt = new ConsoleWindowHumanPrompt(Timeout, OpenScripted(windows, [null, "y"]));

        // When
        var unanswered = prompt.Ask("Is it standing?");
        var answered = prompt.Ask("Is it standing?");

        // Then
        unanswered.Should().BeNull();
        answered.Should().Be("y");
        windows.Should().HaveCount(2);
        windows[1].Shown.Should().Equal("question: Is it standing?");
    }

    [Fact]
    public void GivenNoAnswerWithinTheTimeout_WhenAsk_ThenKillsTheWindowAndThrows()
    {
        // Given
        List<ScriptedWindow> windows = [];
        using var prompt = new ConsoleWindowHumanPrompt(
            TimeSpan.FromMilliseconds(300), OpenScripted(windows, [ScriptedWindow.NeverAnswers]));

        // When
        var ask = () => prompt.Ask("Is it standing?");

        // Then
        ask.Should().Throw<TimeoutException>().WithMessage("*Is it standing?*");
        windows.Single().WasKilled.Should().BeTrue();
    }

    [Fact]
    public void GivenOpenWindow_WhenDispose_ThenClosesTheWindowAndDeletesItsDirectory()
    {
        // Given
        List<ScriptedWindow> windows = [];
        var prompt = new ConsoleWindowHumanPrompt(Timeout, OpenScripted(windows, []));
        prompt.Tell("Standing up.");
        var window = windows.Single();
        window.WaitUntilShown(1);

        // When
        prompt.Dispose();

        // Then
        window.HasExited.Should().BeTrue();
        window.WasKilled.Should().BeFalse("the window is asked to close, not killed");
        window.Directory.Exists.Should().BeFalse();
    }

    static Func<DirectoryInfo, int, PromptWindow> OpenScripted(List<ScriptedWindow> windows, string?[] answers)
    {
        var remaining = new Queue<string?>(answers);
        return (directory, first) =>
        {
            ScriptedWindow window = new(directory, first, remaining);
            windows.Add(window);
            return window;
        };
    }

    /// <summary>
    /// Plays the PowerShell window's part of the file protocol: shows messages, answers questions with the next
    /// scripted answer, closes without answering on a null answer, and exits when told to close.
    /// </summary>
    sealed class ScriptedWindow : PromptWindow
    {
        public const string NeverAnswers = "\0never";

        readonly Queue<string?> _answers;
        readonly CancellationTokenSource _killed = new();
        readonly Task _loop;
        readonly List<string> _shown = [];

        public ScriptedWindow(DirectoryInfo directory, int first, Queue<string?> answers)
        {
            Directory = directory;
            _answers = answers;
            _loop = Task.Run(() => Run(first));
        }

        public DirectoryInfo Directory { get; }

        public IReadOnlyList<string> Shown
        {
            get { lock (_shown) return [.. _shown]; }
        }

        public bool WasKilled => _killed.IsCancellationRequested;

        public bool HasExited => _loop.IsCompleted;

        public bool WaitForExit(TimeSpan timeout) => _loop.Wait(timeout);

        public void Kill() => _killed.Cancel();

        public void Dispose() => _killed.Dispose();

        public void WaitUntilShown(int count)
        {
            var deadline = DateTime.UtcNow + Timeout;
            while (Shown.Count < count && DateTime.UtcNow < deadline)
                Thread.Sleep(10);
        }

        void Run(int first)
        {
            var next = first;
            while (!_killed.IsCancellationRequested)
            {
                var message = ConsoleWindowHumanPrompt.PathFor(Directory, next, "message");
                var question = ConsoleWindowHumanPrompt.PathFor(Directory, next, "question");
                var close = ConsoleWindowHumanPrompt.PathFor(Directory, next, "close");

                if (File.Exists(message))
                {
                    Show($"message: {File.ReadAllText(message)}");
                    next++;
                }
                else if (File.Exists(question))
                {
                    Show($"question: {File.ReadAllText(question)}");
                    if (!TryAnswer(next))
                        return;
                    next++;
                }
                else if (File.Exists(close))
                    return;
                else
                    Thread.Sleep(10);
            }
        }

        // False when the script closes the window instead of answering, or never answers and the window was killed.
        bool TryAnswer(int question)
        {
            var answer = _answers.Dequeue();
            if (answer is null)
                return false;
            if (answer == NeverAnswers)
            {
                _killed.Token.WaitHandle.WaitOne();
                return false;
            }

            var path = ConsoleWindowHumanPrompt.PathFor(Directory, question, "answer");
            File.WriteAllText(path + ".tmp", answer);
            File.Move(path + ".tmp", path);
            return true;
        }

        void Show(string line)
        {
            lock (_shown) _shown.Add(line);
        }
    }
}
