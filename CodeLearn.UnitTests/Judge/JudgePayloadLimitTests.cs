using CodeLearn.Judge.Data;
using CodeLearn.Judge.DTOs.Client;
using CodeLearn.Judge.Services.Client;
using CodeLearn.Judge.Services.Judge;
using CodeLearn.Shared.Exceptions;
using NSubstitute;

namespace CodeLearn.UnitTests.Judge;

public sealed class JudgePayloadLimitTests
{
    private readonly JudgeService _sut = new(
        Substitute.For<IJudgeDbContext>(),
        Substitute.For<IJudge0Client>(),
        Substitute.For<IJudgeSubmissionQueue>());

    [Fact]
    public async Task RunCodeAsync_SourceCodeExceeds64Kb_ThrowsPayloadTooLarge()
    {
        var oversizedCode = new string('a', 64 * 1024 + 1);

        var ex = await Assert.ThrowsAsync<AppException>(() =>
            _sut.RunCodeAsync(Guid.NewGuid(), new RunCodeRequest(Guid.NewGuid(), Guid.NewGuid(), oversizedCode, null)));

        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("PAYLOAD_TOO_LARGE", ex.ErrorCode);
    }

    [Fact]
    public async Task RunCodeAsync_CustomInputExceeds64Kb_ThrowsPayloadTooLarge()
    {
        var oversizedInput = new string('1', 64 * 1024 + 1);

        var ex = await Assert.ThrowsAsync<AppException>(() =>
            _sut.RunCodeAsync(Guid.NewGuid(), new RunCodeRequest(Guid.NewGuid(), Guid.NewGuid(), "print(1)", oversizedInput)));

        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("PAYLOAD_TOO_LARGE", ex.ErrorCode);
    }

    [Fact]
    public async Task SubmitCodeAsync_SourceCodeExceeds64Kb_ThrowsPayloadTooLarge()
    {
        var oversizedCode = new string('b', 64 * 1024 + 1);

        var ex = await Assert.ThrowsAsync<AppException>(() =>
            _sut.SubmitCodeAsync(Guid.NewGuid(), new SubmitCodeRequest(Guid.NewGuid(), Guid.NewGuid(), oversizedCode)));

        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("PAYLOAD_TOO_LARGE", ex.ErrorCode);
    }
}
