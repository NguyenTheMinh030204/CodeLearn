namespace CodeLearn.Shared.Notifications;

public static class NotificationCategories
{
    public const string Learning = "learning";
    public const string Exercise = "exercise";
    public const string Achievement = "achievement";
    public const string System = "system";

    private static readonly HashSet<string> ValidSet = new(StringComparer.OrdinalIgnoreCase)
    {
        Learning,
        Exercise,
        Achievement,
        System
    };

    public static bool IsValid(string? category)
        => !string.IsNullOrWhiteSpace(category) && ValidSet.Contains(category.Trim());

    public static string Normalize(string? category)
    {
        if (string.IsNullOrWhiteSpace(category))
        {
            return System;
        }

        var normalized = category.Trim().ToLowerInvariant();
        return ValidSet.Contains(normalized) ? normalized : System;
    }
}
