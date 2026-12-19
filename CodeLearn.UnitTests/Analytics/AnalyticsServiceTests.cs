using System.Text.Json;
using CodeLearn.Analytics.Data;
using CodeLearn.Analytics.DTOs.Client;
using CodeLearn.Analytics.Services.Client;
using CodeLearn.Shared.Caching;
using CodeLearn.Shared.Exceptions;
using NSubstitute;

namespace CodeLearn.UnitTests.Analytics;

public sealed class AnalyticsServiceTests
{
    private readonly IAnalyticsDbContext _db = Substitute.For<IAnalyticsDbContext>();
    private readonly IRedisCacheService _cache = Substitute.For<IRedisCacheService>();
    private readonly AnalyticsService _sut;

    public AnalyticsServiceTests()
    {
        _sut = new AnalyticsService(_db, _cache);
    }

    [Fact]
    public async Task GetLeaderboardAsync_CacheHit_ReturnsCachedRowsAndMarksCurrentUser()
    {
        var currentUserId = Guid.NewGuid();
        var otherUserId = Guid.NewGuid();
        var cachedRows = new List<LeaderboardEntryDto>
        {
            new(1, otherUserId, "User A", null, 10, 200, 12, false),
            new(2, currentUserId, "User B", null, 8, 150, 9, false)
        };

        _cache.GetAsync("analytics:leaderboard:all")
            .Returns(JsonSerializer.Serialize(cachedRows));

        var result = await _sut.GetLeaderboardAsync(currentUserId, "invalid-period");

        Assert.Equal(2, result.Count);
        Assert.False(result[0].IsCurrentUser);
        Assert.True(result[1].IsCurrentUser);
        await _db.DidNotReceive().GetLeaderboardRawAsync(Arg.Any<DateTimeOffset?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetLeaderboardAsync_CacheMiss_QueriesDbAndCachesResult()
    {
        var userId = Guid.NewGuid();
        var dbRows = new List<LeaderboardEntryDto>
        {
            new(1, userId, "User A", null, 5, 100, 6, false)
        };

        _cache.GetAsync("analytics:leaderboard:week").Returns((string?)null);
        _db.GetLeaderboardRawAsync(Arg.Any<DateTimeOffset?>(), Arg.Any<CancellationToken>()).Returns(dbRows);

        var result = await _sut.GetLeaderboardAsync(userId, "WEEK");

        Assert.Single(result);
        Assert.True(result[0].IsCurrentUser);
        await _cache.Received(1).SetAsync(
            "analytics:leaderboard:week",
            Arg.Any<string>(),
            TimeSpan.FromSeconds(60));
    }

    [Theory]
    [InlineData(0, 365)]
    [InlineData(-10, 365)]
    [InlineData(7, 30)]
    [InlineData(90, 90)]
    [InlineData(999, 365)]
    public async Task GetMyActivityHeatmapAsync_ClampsDaysToValidRange(int requestedDays, int expectedDays)
    {
        var userId = Guid.NewGuid();
        _db.GetActivityHeatmapAsync(userId, expectedDays, false, Arg.Any<CancellationToken>())
            .Returns(new ActivityHeatmapDto(1, 3, true, 1, 2, []));

        var result = await _sut.GetMyActivityHeatmapAsync(userId, requestedDays);

        Assert.Equal(1, result.CurrentStreak);
        await _db.Received(1).GetActivityHeatmapAsync(userId, expectedDays, false, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetPublicActivityHeatmapAsync_UnknownUser_ThrowsNotFoundException()
    {
        var userId = Guid.NewGuid();
        _db.GetActivityHeatmapAsync(userId, 365, true, Arg.Any<CancellationToken>())
            .Returns((ActivityHeatmapDto?)null);

        var ex = await Assert.ThrowsAsync<NotFoundException>(
            () => _sut.GetPublicActivityHeatmapAsync(userId, 365));

        Assert.Equal("LEARNER_NOT_FOUND", ex.ErrorCode);
    }

    [Fact]
    public async Task GetPublicLearnerProfileAsync_UnknownUser_ThrowsNotFoundException()
    {
        var userId = Guid.NewGuid();
        _db.GetPublicLearnerProfileAsync(userId, Arg.Any<CancellationToken>())
            .Returns((PublicLearnerProfileDto?)null);

        var ex = await Assert.ThrowsAsync<NotFoundException>(
            () => _sut.GetPublicLearnerProfileAsync(userId));

        Assert.Equal("LEARNER_NOT_FOUND", ex.ErrorCode);
    }
}
