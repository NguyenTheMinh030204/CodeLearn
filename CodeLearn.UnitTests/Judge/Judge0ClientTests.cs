using System.Net;
using System.Text;
using System.Text.Json;
using CodeLearn.Judge.Services.Judge;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CodeLearn.UnitTests.Judge;

public sealed class Judge0ClientTests
{
    [Theory]
    [InlineData(3, "42\n", "42", 300000, 262144, "Memory Limit Exceeded")]
    [InlineData(4, "0\n", "42", 300000, 262144, "Memory Limit Exceeded")]
    [InlineData(11, "", "42", 300000, 262144, "Memory Limit Exceeded")]
    [InlineData(3, "42\n", "42", 128000, 262144, "Accepted")]
    [InlineData(5, "", "42", 300000, 262144, "Time Limit Exceeded")]
    [InlineData(6, "", "42", 300000, 262144, "Compilation Error")]
    public void MapStatus_EnforcesMemoryLimitAndVerdictPrecedence(
        int statusId,
        string stdout,
        string expected,
        int memoryKb,
        int memoryLimitKb,
        string expectedStatus)
    {
        var result = Judge0Client.MapStatus(statusId, stdout, expected, memoryKb, memoryLimitKb);

        Assert.Equal(expectedStatus, result);
    }

    [Fact]
    public async Task ExecuteAsync_TransientPollError_RetriesAndReturnsAccepted()
    {
        var callCount = 0;
        var handler = new StubHttpMessageHandler(_ =>
        {
            callCount++;
            if (callCount == 1)
            {
                return JsonResponse(new { token = "tok-123", status = new { id = 1, description = "In Queue" } });
            }
            if (callCount == 2)
            {
                throw new HttpRequestException("Transient network glitch");
            }

            return JsonResponse(new
            {
                token = "tok-123",
                stdout = Convert.ToBase64String(Encoding.UTF8.GetBytes("42\n")),
                time = "0.015",
                memory = 10240,
                status = new { id = 3, description = "Accepted" }
            });
        });

        using var httpClient = new HttpClient(handler);
        var sut = new Judge0Client(
            httpClient,
            Options.Create(new Judge0Options { BaseUrl = "http://judge0.local" }),
            NullLogger<Judge0Client>.Instance);

        var result = await sut.ExecuteAsync(new Judge0ExecutionRequest(71, "print(42)", "", "42", 2000, 262144));

        Assert.Equal("Accepted", result.Status);
        Assert.Equal(15, result.ExecutionTimeMs);
        Assert.Equal(10240, result.MemoryUsedKb);
        Assert.Equal(3, callCount);
    }

    private static HttpResponseMessage JsonResponse(object payload) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }
}
