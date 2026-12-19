using CodeLearn.Analytics.DTOs.Client;

namespace CodeLearn.Analytics.Services.Client;

/// <summary>
/// Pure calculation helper for activity heatmaps and streaks in Vietnam time (UTC+07:00),
/// separated from EF Core queries for clarity and unit testability.
/// </summary>
public static class ActivityHeatmapCalculator
{
    public static ActivityHeatmapDto Build(
        IReadOnlyDictionary<DateOnly, int> lessonsByDate,
        IReadOnlyDictionary<DateOnly, int> submissionsByDate,
        DateOnly todayVn,
        int days)
    {
        var activeDates = new SortedSet<DateOnly>();
        foreach (var kv in lessonsByDate)
        {
            if (kv.Value > 0) activeDates.Add(kv.Key);
        }
        foreach (var kv in submissionsByDate)
        {
            if (kv.Value > 0) activeDates.Add(kv.Key);
        }

        var isActiveToday = activeDates.Contains(todayVn);

        // Keep the active streak alive until the end of today (UTC+07:00) if yesterday had activity.
        var currentStreak = 0;
        var streakCursor = isActiveToday ? todayVn : todayVn.AddDays(-1);
        while (activeDates.Contains(streakCursor))
        {
            currentStreak++;
            streakCursor = streakCursor.AddDays(-1);
        }

        var longestStreak = 0;
        var runningStreak = 0;
        DateOnly? prevDate = null;
        foreach (var d in activeDates)
        {
            runningStreak = prevDate.HasValue && d == prevDate.Value.AddDays(1)
                ? runningStreak + 1
                : 1;
            if (runningStreak > longestStreak)
            {
                longestStreak = runningStreak;
            }
            prevDate = d;
        }

        var startDay = todayVn.AddDays(-(days - 1));
        var heatmapDays = new List<ActivityHeatmapDayDto>(days);
        var totalActiveDays = 0;
        var totalActivities = 0;

        for (var offset = 0; offset < days; offset++)
        {
            var day = startDay.AddDays(offset);
            var lessons = lessonsByDate.GetValueOrDefault(day);
            var subs = submissionsByDate.GetValueOrDefault(day);
            var total = lessons + subs;
            var level = total switch
            {
                0 => 0,
                <= 2 => 1,
                <= 5 => 2,
                <= 9 => 3,
                _ => 4
            };

            if (total > 0)
            {
                totalActiveDays++;
                totalActivities += total;
            }

            heatmapDays.Add(new ActivityHeatmapDayDto(
                day.ToString("yyyy-MM-dd"),
                lessons,
                subs,
                total,
                level));
        }

        return new ActivityHeatmapDto(
            currentStreak,
            longestStreak,
            isActiveToday,
            totalActiveDays,
            totalActivities,
            heatmapDays);
    }
}
