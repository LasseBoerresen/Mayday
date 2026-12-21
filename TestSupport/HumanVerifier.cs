using System.Text.RegularExpressions;
using Xunit;
using Xunit.Abstractions;

namespace TestSupport;

/// <summary>
/// Asks the human watching the robot a yes/no question, for manual tests whose outcome only a person can see. The
/// human may follow the yes or no with a comment on what they saw, which reaches whoever reads the test's result.
/// </summary>
/// <param name="prompt">Where the human sees the questions and types the answers.</param>
/// <param name="output">The test's output, where every question, verdict and comment is written.</param>
public sealed partial class HumanVerifier(HumanPrompt prompt, ITestOutputHelper output)
{
    /// <summary>Thrown when the human closes the prompt without answering.</summary>
    public sealed class NoAnswerException(string question)
        : Exception($"No answer was given to: {question}");

    /// <summary>
    /// Shows <paramref name="message"/> to the human without asking anything, for example what the robot is doing
    /// between questions.
    /// </summary>
    public void Tell(string message) => prompt.Tell(message);

    /// <summary>
    /// Asks <paramref name="question"/> until the human answers yes (<c>y</c>/<c>yes</c>) or no (<c>n</c>/<c>no</c>),
    /// ignoring case and surrounding spaces, optionally followed by a comment, as in <c>y the rear left leg
    /// lagged</c>. Writes the question, the verdict and the comment to the test's output. Returns on yes; on no, fails
    /// the test with <paramref name="failureMessage"/> followed by the comment.
    /// </summary>
    /// <exception cref="NoAnswerException">The human gave no answer.</exception>
    /// <exception cref="Xunit.Sdk.FailException">The human answered no.</exception>
    public void Confirm(string question, string failureMessage)
    {
        var (confirmed, comment) = Ask(question);
        var commentText = comment.Length == 0 ? "" : $" The person watching commented: {comment}";
        output.WriteLine($"{question} -> {(confirmed ? "yes" : "no")}.{commentText}");

        if (!confirmed)
            Assert.Fail(failureMessage + commentText);
    }

    (bool Confirmed, string Comment) Ask(string question)
    {
        var prefix = "";

        while (true)
        {
            var answer = prompt.Ask($"{prefix}{question} (y/n, optionally followed by a comment on what you saw)")
                ?? throw new NoAnswerException(question);

            var match = Answer().Match(answer);
            if (match.Success)
                return (
                    match.Groups["verdict"].Value.StartsWith("y", StringComparison.OrdinalIgnoreCase),
                    match.Groups["comment"].Value.Trim());

            prefix = "Please answer y or n, optionally followed by a comment. ";
        }
    }

    // The verdict is the first word; punctuation such as "y," or "n:" may separate it from the comment.
    [GeneratedRegex(@"^\s*(?<verdict>yes|y|no|n)\b[\s,.:;!-]*(?<comment>.*)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex Answer();
}
