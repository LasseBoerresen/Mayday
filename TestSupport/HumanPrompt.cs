using System.Diagnostics;

namespace TestSupport;

/// <summary>Shows questions and messages to a human and returns the lines they type.</summary>
public interface HumanPrompt
{
    /// <summary>Returns the human's answer to <paramref name="question"/>, or null when they gave none.</summary>
    string? Ask(string question);

    /// <summary>Shows <paramref name="message"/> to the human without waiting for an answer.</summary>
    void Tell(string message);
}

/// <summary>
/// Asks in a separate console window, because the test host has no interactive console: <c>dotnet test</c> and IDE
/// runners redirect its standard input. One window opens at the first question or message and stays open, showing
/// every question, answer and message in order, until the prompt is disposed or the test process ends. Windows only.
/// </summary>
public sealed class ConsoleWindowHumanPrompt : HumanPrompt, IDisposable
{
    static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(50);
    static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(2);

    readonly TimeSpan _timeout;
    readonly Func<DirectoryInfo, int, PromptWindow> _openWindow;
    readonly Lock _gate = new();
    DirectoryInfo? _directory;
    PromptWindow? _window;
    int _sequence;
    bool _disposed;

    /// <param name="timeout">How long <see cref="Ask"/> waits for an answer.</param>
    public ConsoleWindowHumanPrompt(TimeSpan timeout) : this(timeout, OpenPowerShellWindow)
    {
    }

    /// <param name="timeout">How long <see cref="Ask"/> waits for an answer.</param>
    /// <param name="openWindow">
    /// Opens a window on the exchange directory that starts reading at the given sequence number.
    /// </param>
    internal ConsoleWindowHumanPrompt(TimeSpan timeout, Func<DirectoryInfo, int, PromptWindow> openWindow)
    {
        _timeout = timeout;
        _openWindow = openWindow;
        // Manual tests keep their prompt in a static field, which is never disposed: close the window with the process.
        AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
    }

    /// <summary>
    /// Shows <paramref name="question"/> in the window, opening it if none is open, and waits for the typed answer.
    /// Returns null when the window is closed without answering; the next question or message then opens a new one.
    /// </summary>
    /// <exception cref="PlatformNotSupportedException">Not running on Windows.</exception>
    /// <exception cref="TimeoutException">No answer within the timeout; the window is closed.</exception>
    /// <exception cref="ObjectDisposedException">The prompt was disposed.</exception>
    public string? Ask(string question)
    {
        lock (_gate)
        {
            var window = EnsureWindow();
            var number = Post("question", question);
            var answerPath = PathFor(_directory!, number, "answer");
            var waited = Stopwatch.StartNew();

            while (true)
            {
                if (File.Exists(answerPath))
                    return File.ReadAllText(answerPath);

                if (window.HasExited)
                {
                    CloseWindow();
                    return null;
                }

                if (waited.Elapsed > _timeout)
                {
                    CloseWindow();
                    throw new TimeoutException($"No answer within {_timeout} to: {question}");
                }

                Thread.Sleep(PollInterval);
            }
        }
    }

    /// <summary>
    /// Shows <paramref name="message"/> in the window, opening it if none is open, and returns at once.
    /// </summary>
    /// <exception cref="PlatformNotSupportedException">Not running on Windows.</exception>
    /// <exception cref="ObjectDisposedException">The prompt was disposed.</exception>
    public void Tell(string message)
    {
        lock (_gate)
        {
            EnsureWindow();
            Post("message", message);
        }
    }

    /// <summary>Closes the window, if one is open, and deletes the files it used.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
                return;

            _disposed = true;
            AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;

            if (_window is { HasExited: false })
                Post("close", "");
            CloseWindow();

            try
            {
                _directory?.Delete(recursive: true);
            }
            catch (IOException)
            {
                // A window that would not close may still hold a file; the directory is under the user's temp folder.
            }
        }
    }

    /// <summary>The path of exchange file <paramref name="number"/> of <paramref name="kind"/>.</summary>
    // The protocol between this class and its window: the test process writes NNNNNN.message.txt,
    // NNNNNN.question.txt or NNNNNN.close.txt, numbered in order; the window reads them in that order and answers a
    // question with NNNNNN.answer.txt. Each file is written under another name and then renamed, so neither side
    // reads one half written.
    internal static string PathFor(DirectoryInfo directory, int number, string kind) =>
        Path.Combine(directory.FullName, $"{number:D6}.{kind}.txt");

    PromptWindow EnsureWindow()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_window is { HasExited: false })
            return _window;

        CloseWindow();
        _directory ??= Directory.CreateTempSubdirectory("mayday-human-prompt-");
        _window = _openWindow(_directory, _sequence + 1);
        return _window;
    }

    int Post(string kind, string text)
    {
        var number = ++_sequence;
        var path = PathFor(_directory!, number, kind);
        File.WriteAllText(path + ".tmp", text);
        File.Move(path + ".tmp", path);
        return number;
    }

    // Waits briefly for a window asked to close, kills one that does not, and forgets it.
    void CloseWindow()
    {
        if (_window is null)
            return;

        if (!_window.HasExited && !_window.WaitForExit(_disposed ? CloseTimeout : TimeSpan.Zero))
        {
            _window.Kill();
            // Kill only requests termination; wait so the window releases its files before the directory goes.
            _window.WaitForExit(CloseTimeout);
        }

        _window.Dispose();
        _window = null;
    }

    void OnProcessExit(object? sender, EventArgs e) => Dispose();

    static PromptWindow OpenPowerShellWindow(DirectoryInfo directory, int first)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException($"{nameof(ConsoleWindowHumanPrompt)} needs Windows.");

        var scriptPath = Path.Combine(directory.FullName, "prompt.ps1");
        File.WriteAllText(scriptPath, WindowScript);

        var process = Process.Start(new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = $"-NoProfile -ExecutionPolicy Bypass -File \"{scriptPath}\" "
                + $"-Directory \"{directory.FullName}\" -First {first} -ParentId {Environment.ProcessId}",
            UseShellExecute = true,
        }) ?? throw new InvalidOperationException("Could not open the prompt window.");

        return new ProcessPromptWindow(process);
    }

    // Reads the exchange files in order (see PathFor). It also exits when the test process is gone, so a killed test
    // run does not leave the window open.
    const string WindowScript = """
        param([string] $Directory, [int] $First, [int] $ParentId)
        $host.UI.RawUI.WindowTitle = 'Mayday manual test'
        $next = $First
        while ($true) {
            $prefix = Join-Path $Directory ('{0:D6}' -f $next)
            if (Test-Path -LiteralPath "$prefix.message.txt") {
                Write-Host (Get-Content -Raw -Encoding UTF8 -LiteralPath "$prefix.message.txt")
                $next++
            }
            elseif (Test-Path -LiteralPath "$prefix.question.txt") {
                Write-Host ''
                Write-Host (Get-Content -Raw -Encoding UTF8 -LiteralPath "$prefix.question.txt") -ForegroundColor Yellow
                $answer = Read-Host 'Answer'
                Set-Content -LiteralPath "$prefix.answer.txt.tmp" -Value $answer -NoNewline -Encoding UTF8
                Move-Item -LiteralPath "$prefix.answer.txt.tmp" -Destination "$prefix.answer.txt"
                Write-Host ''
                $next++
            }
            elseif ((Test-Path -LiteralPath "$prefix.close.txt") -or
                    -not (Get-Process -Id $ParentId -ErrorAction SilentlyContinue)) {
                exit
            }
            else {
                Start-Sleep -Milliseconds 100
            }
        }
        """;

    sealed class ProcessPromptWindow(Process process) : PromptWindow
    {
        public bool HasExited => process.HasExited;

        public bool WaitForExit(TimeSpan timeout) => process.WaitForExit(timeout);

        public void Kill() => process.Kill();

        public void Dispose() => process.Dispose();
    }
}

/// <summary>The window a <see cref="ConsoleWindowHumanPrompt"/> shows its questions and messages in.</summary>
internal interface PromptWindow : IDisposable
{
    /// <summary>Whether the window has closed.</summary>
    bool HasExited { get; }

    /// <summary>Waits up to <paramref name="timeout"/> for the window to close; returns whether it did.</summary>
    bool WaitForExit(TimeSpan timeout);

    /// <summary>Closes the window without waiting for it.</summary>
    void Kill();
}
