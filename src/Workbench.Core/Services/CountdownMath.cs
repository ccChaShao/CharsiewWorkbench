namespace Workbench.Core.Services;

public readonly record struct CountdownParts(int Days, int Hours, int Minutes, int Seconds);

public static class CountdownMath
{
    public static TimeSpan Remaining(DateTime targetAt, DateTime now)
    {
        var remaining = targetAt - now;
        return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
    }

    public static CountdownParts Split(TimeSpan remaining)
    {
        if (remaining <= TimeSpan.Zero)
        {
            return new CountdownParts(0, 0, 0, 0);
        }

        var totalSeconds = (long)Math.Floor(remaining.TotalSeconds);
        var days = (int)(totalSeconds / 86400);
        var hours = (int)(totalSeconds % 86400 / 3600);
        var minutes = (int)(totalSeconds % 3600 / 60);
        var seconds = (int)(totalSeconds % 60);
        return new CountdownParts(days, hours, minutes, seconds);
    }

    public static double Progress(DateTime startedAt, DateTime targetAt, DateTime now)
    {
        var totalSeconds = (targetAt - startedAt).TotalSeconds;
        if (totalSeconds <= 0)
        {
            return now >= targetAt ? 1 : 0;
        }

        var elapsedSeconds = (now - startedAt).TotalSeconds;
        return Math.Clamp(elapsedSeconds / totalSeconds, 0, 1);
    }

    public static string FormatClock(TimeSpan remaining)
    {
        if (remaining < TimeSpan.Zero)
        {
            remaining = TimeSpan.Zero;
        }

        var totalSeconds = (int)Math.Ceiling(remaining.TotalSeconds);
        var minutes = totalSeconds / 60;
        var seconds = totalSeconds % 60;
        return $"{minutes:00}:{seconds:00}";
    }

    public static DateTime NextFridayEvening(DateTime now)
    {
        const int targetDay = (int)DayOfWeek.Friday;
        var daysAhead = (targetDay - (int)now.DayOfWeek + 7) % 7;
        var candidate = now.Date.AddDays(daysAhead).AddHours(18);
        if (candidate <= now)
        {
            candidate = candidate.AddDays(7);
        }

        return candidate;
    }
}
