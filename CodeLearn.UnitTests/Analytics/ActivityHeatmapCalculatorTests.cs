using CodeLearn.Analytics.Services.Client;

namespace CodeLearn.UnitTests.Analytics;

public sealed class ActivityHeatmapCalculatorTests
{
    [Fact]
    public void Build_EmptyActivity_ReturnsZeroStreaksAndFullWindow()
    {
        var today = new DateOnly(2026, 12, 19);

        var result = ActivityHeatmapCalculator.Build(
            new Dictionary<DateOnly, int>(),
            new Dictionary<DateOnly, int>(),
            today,
            30);

        Assert.Equal(0, result.CurrentStreak);
        Assert.Equal(0, result.LongestStreak);
        Assert.False(result.IsActiveToday);
        Assert.Equal(0, result.TotalActiveDays);
        Assert.Equal(0, result.TotalActivities);
        Assert.Equal(30, result.Days.Count);
        Assert.Equal("2026-11-20", result.Days[0].Date);
        Assert.Equal("2026-12-19", result.Days[^1].Date);
        Assert.All(result.Days, d => Assert.Equal(0, d.Level));
    }

    [Fact]
    public void Build_ActiveTodayAndPreviousDays_ComputesCurrentAndLongestStreak()
    {
        var today = new DateOnly(2026, 12, 19);
        var lessons = new Dictionary<DateOnly, int>
        {
            [today] = 1,
            [today.AddDays(-1)] = 2,
            [today.AddDays(-2)] = 1,
            // Chuỗi 4 ngày trong quá khứ nằm ngoài khung 30 ngày gần nhất
            [today.AddDays(-40)] = 1,
            [today.AddDays(-41)] = 1,
            [today.AddDays(-42)] = 1,
            [today.AddDays(-43)] = 1
        };
        var subs = new Dictionary<DateOnly, int>
        {
            [today] = 3
        };

        var result = ActivityHeatmapCalculator.Build(lessons, subs, today, 30);

        Assert.True(result.IsActiveToday);
        Assert.Equal(3, result.CurrentStreak);
        Assert.Equal(4, result.LongestStreak);
        Assert.Equal(3, result.TotalActiveDays);
        Assert.Equal(7, result.TotalActivities);
        Assert.Equal(4, result.Days[^1].Total);
        Assert.Equal(2, result.Days[^1].Level);
    }

    [Fact]
    public void Build_InactiveTodayButActiveYesterday_KeepsStreakAlive()
    {
        var today = new DateOnly(2026, 12, 19);
        var subs = new Dictionary<DateOnly, int>
        {
            [today.AddDays(-1)] = 1,
            [today.AddDays(-2)] = 2
        };

        var result = ActivityHeatmapCalculator.Build(
            new Dictionary<DateOnly, int>(),
            subs,
            today,
            30);

        Assert.False(result.IsActiveToday);
        Assert.Equal(2, result.CurrentStreak);
        Assert.Equal(2, result.LongestStreak);
    }

    [Fact]
    public void Build_InactiveTodayAndYesterday_ResetsCurrentStreakToZero()
    {
        var today = new DateOnly(2026, 12, 19);
        var subs = new Dictionary<DateOnly, int>
        {
            [today.AddDays(-2)] = 1,
            [today.AddDays(-3)] = 1
        };

        var result = ActivityHeatmapCalculator.Build(
            new Dictionary<DateOnly, int>(),
            subs,
            today,
            30);

        Assert.False(result.IsActiveToday);
        Assert.Equal(0, result.CurrentStreak);
        Assert.Equal(2, result.LongestStreak);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(2, 1)]
    [InlineData(3, 2)]
    [InlineData(5, 2)]
    [InlineData(6, 3)]
    [InlineData(9, 3)]
    [InlineData(10, 4)]
    [InlineData(25, 4)]
    public void Build_ActivityCount_MapsToExpectedHeatmapLevel(int total, int expectedLevel)
    {
        var today = new DateOnly(2026, 12, 19);
        var subs = total > 0
            ? new Dictionary<DateOnly, int> { [today] = total }
            : new Dictionary<DateOnly, int>();

        var result = ActivityHeatmapCalculator.Build(
            new Dictionary<DateOnly, int>(),
            subs,
            today,
            30);

        Assert.Equal(expectedLevel, result.Days[^1].Level);
    }
}
