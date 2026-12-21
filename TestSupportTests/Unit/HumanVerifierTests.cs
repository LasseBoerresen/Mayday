using AwesomeAssertions;
using TestSupport;
using Xunit;
using Xunit.Abstractions;
using Xunit.Sdk;

namespace TestSupportTests.Unit;

public class HumanVerifierTests
{
    const string Question = "Did it move?";
    const string FailureMessage = "It did not move.";

    public record TestInput(
        string TestId,
        string?[] Answers,
        bool ExpectedConfirmation,
        string ExpectedOutput,
        int ExpectedQuestionsAsked);

    public static TheoryData<TestInput> AnswerCases =>
    [
        new(TestId: "y", Answers: ["y"], ExpectedConfirmation: true,
            ExpectedOutput: "Did it move? -> yes.", ExpectedQuestionsAsked: 1),
        new(TestId: "yes, upper case and padded", Answers: [" YES "], ExpectedConfirmation: true,
            ExpectedOutput: "Did it move? -> yes.", ExpectedQuestionsAsked: 1),
        new(TestId: "n", Answers: ["n"], ExpectedConfirmation: false,
            ExpectedOutput: "Did it move? -> no.", ExpectedQuestionsAsked: 1),
        new(TestId: "no", Answers: ["No"], ExpectedConfirmation: false,
            ExpectedOutput: "Did it move? -> no.", ExpectedQuestionsAsked: 1),
        new(TestId: "unclear, then y", Answers: ["maybe", "", "yellow", "y"], ExpectedConfirmation: true,
            ExpectedOutput: "Did it move? -> yes.", ExpectedQuestionsAsked: 4),
        new(TestId: "y with a comment", Answers: ["y legs moved but the rear left lagged"],
            ExpectedConfirmation: true,
            ExpectedOutput: "Did it move? -> yes. The person watching commented: legs moved but the rear left lagged",
            ExpectedQuestionsAsked: 1),
        new(TestId: "No, with punctuation and a comment", Answers: ["No, it tipped over "],
            ExpectedConfirmation: false,
            ExpectedOutput: "Did it move? -> no. The person watching commented: it tipped over",
            ExpectedQuestionsAsked: 1),
    ];

    [Theory]
    [MemberData(nameof(AnswerCases))]
    public void GivenAnswers_WhenConfirm_ThenPassesOnYesAndWritesTheFirstClearAnswerWithItsComment(TestInput input)
    {
        // Given
        ScriptedHumanPrompt prompt = new(input.Answers);
        RecordingTestOutput output = new();
        HumanVerifier verifier = new(prompt, output);

        // When
        var confirm = () => verifier.Confirm(Question, FailureMessage);

        // Then
        if (input.ExpectedConfirmation)
            confirm.Should().NotThrow(input.TestId);
        else
            confirm.Should().Throw<FailException>(input.TestId);
        output.Lines.Should().Equal([input.ExpectedOutput], input.TestId);
        prompt.Questions.Should().HaveCount(input.ExpectedQuestionsAsked, input.TestId);
    }

    [Fact]
    public void GivenNoWithAComment_WhenConfirm_ThenFailsWithTheFailureMessageAndTheComment()
    {
        // Given
        ScriptedHumanPrompt prompt = new(["n it tipped over"]);
        HumanVerifier verifier = new(prompt, new RecordingTestOutput());

        // When
        var confirm = () => verifier.Confirm(Question, FailureMessage);

        // Then
        confirm.Should().Throw<FailException>()
            .WithMessage("It did not move. The person watching commented: it tipped over");
    }

    [Fact]
    public void GivenPlainNo_WhenConfirm_ThenFailsWithTheFailureMessageAlone()
    {
        // Given
        ScriptedHumanPrompt prompt = new(["n"]);
        HumanVerifier verifier = new(prompt, new RecordingTestOutput());

        // When
        var confirm = () => verifier.Confirm(Question, FailureMessage);

        // Then
        confirm.Should().Throw<FailException>().WithMessage(FailureMessage);
    }

    [Fact]
    public void GivenQuestion_WhenConfirm_ThenAsksItWithTheAllowedAnswersAndInvitesAComment()
    {
        // Given
        ScriptedHumanPrompt prompt = new(["y"]);
        HumanVerifier verifier = new(prompt, new RecordingTestOutput());

        // When
        verifier.Confirm(Question, FailureMessage);

        // Then
        prompt.Questions.Single().Should().Contain(Question).And.Contain("y/n").And.Contain("comment");
    }

    [Fact]
    public void GivenUnclearAnswer_WhenConfirm_ThenAsksAgainSayingACommentMayFollow()
    {
        // Given
        ScriptedHumanPrompt prompt = new(["maybe", "y"]);
        HumanVerifier verifier = new(prompt, new RecordingTestOutput());

        // When
        verifier.Confirm(Question, FailureMessage);

        // Then
        prompt.Questions[1].Should().StartWith("Please answer y or n, optionally followed by a comment. ");
    }

    [Fact]
    public void GivenHumanGivesNoAnswer_WhenConfirm_ThenThrows()
    {
        // Given
        ScriptedHumanPrompt prompt = new([null]);
        HumanVerifier verifier = new(prompt, new RecordingTestOutput());

        // When
        var confirm = () => verifier.Confirm(Question, FailureMessage);

        // Then
        confirm.Should().Throw<HumanVerifier.NoAnswerException>();
    }

    [Fact]
    public void GivenMessage_WhenTell_ThenShowsItWithoutAsking()
    {
        // Given
        ScriptedHumanPrompt prompt = new([]);
        HumanVerifier verifier = new(prompt, new RecordingTestOutput());

        // When
        verifier.Tell("Rolling to 0.01 rev.");

        // Then
        prompt.Messages.Should().Equal("Rolling to 0.01 rev.");
        prompt.Questions.Should().BeEmpty();
    }

    sealed class ScriptedHumanPrompt(IEnumerable<string?> answers) : HumanPrompt
    {
        readonly Queue<string?> _answers = new(answers);

        public List<string> Questions { get; } = [];

        public List<string> Messages { get; } = [];

        public string? Ask(string question)
        {
            Questions.Add(question);
            return _answers.Dequeue();
        }

        public void Tell(string message) => Messages.Add(message);
    }

    sealed class RecordingTestOutput : ITestOutputHelper
    {
        public List<string> Lines { get; } = [];

        public void WriteLine(string message) => Lines.Add(message);

        public void WriteLine(string format, params object[] args) => Lines.Add(string.Format(format, args));
    }
}
