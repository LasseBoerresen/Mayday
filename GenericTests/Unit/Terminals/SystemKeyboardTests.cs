using Generic.Terminals;
using JetBrains.Annotations;
using Xunit;

namespace GenericTests.Unit.Terminals;

[TestSubject(typeof(SystemKeyboard))]
public class SystemKeyboardTests
{
    // In the gate the test host's input is redirected, so only the failure is checked there. That a console without a key
    // pressed is not waited for is checked only when this runs by hand in one.
    [Fact]
    public async Task GivenNoKeyPressed_WhenReadKey_ThenFailsWithoutAConsoleAndReturnsWithOne()
    {
        // Given
        SystemKeyboard keyboard = new();

        // When
        var exception = await Record.ExceptionAsync(
            () => Task.Run(keyboard.ReadKey).WaitAsync(TimeSpan.FromSeconds(10)));

        // Then
        Assert.Equal(Console.IsInputRedirected, exception is InvalidOperationException);
        Assert.True(exception is null or InvalidOperationException, $"{exception}");
    }
}
