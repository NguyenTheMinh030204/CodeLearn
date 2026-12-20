using System.Text.RegularExpressions;
using CodeLearn.Judge.Services.Client;
using CodeLearn.Judge.Services.Judge;

namespace CodeLearn.UnitTests.Judge;

public sealed class JudgeQueueSecurityTests
{
    [Fact]
    public void BuildSafeErrorMessage_SampleTestCase_ReturnsStderrOrMessage()
    {
        var msg = JudgeQueueService.BuildSafeErrorMessage(true, "Runtime Error", "ZeroDivisionError", "fallback");

        Assert.Equal("ZeroDivisionError", msg);
    }

    [Theory]
    [InlineData("Runtime Error", "SECRET_HIDDEN_INPUT_99999")]
    [InlineData("Time Limit Exceeded", "SECRET_HIDDEN_INPUT_99999")]
    [InlineData("Memory Limit Exceeded", "SECRET_HIDDEN_INPUT_99999")]
    [InlineData("System Error", "NpgsqlException: internal host detail")]
    [InlineData("Wrong Answer", "SECRET_HIDDEN_INPUT_99999")]
    public void BuildSafeErrorMessage_HiddenTestCase_NeverLeaksStderrOrInternalMessage(string status, string sensitiveText)
    {
        var msg = JudgeQueueService.BuildSafeErrorMessage(false, status, sensitiveText, sensitiveText);

        if (msg is not null)
        {
            Assert.DoesNotContain(sensitiveText, msg, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void GenerateSubmissionCode_ProducesEightHexEntropySuffix()
    {
        var now = new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);

        var code = JudgeService.GenerateSubmissionCode(now);

        Assert.Matches(new Regex("^SUB-2612-[0-9A-F]{8}$"), code);
    }
}
