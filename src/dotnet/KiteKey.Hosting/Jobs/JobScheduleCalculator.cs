namespace KiteKey.Hosting.Jobs;

/// <summary>
/// Time-zone-aware schedule evaluation and next-run calculation for <see cref="JobSchedule"/>.
/// </summary>
public static class JobScheduleCalculator
{
    public const string DefaultTimeZoneId = "America/New_York";

    public static TimeZoneInfo ResolveTimeZone(string? timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId))
        {
            return TryFind(DefaultTimeZoneId) ?? TimeZoneInfo.Utc;
        }

        return TryFind(timeZoneId.Trim()) ?? TryFind(DefaultTimeZoneId) ?? TimeZoneInfo.Utc;
    }

    public static DateTimeOffset? ComputeNextRunUtc(JobSchedule schedule, DateTimeOffset? nowUtc = null)
    {
        if (!schedule.IsEnabled || schedule.Cadence == JobCadence.Manual)
        {
            return null;
        }

        var now = (nowUtc ?? DateTimeOffset.UtcNow).ToUniversalTime();
        var tz = ResolveTimeZone(schedule.TimeZoneId);
        var localNow = TimeZoneInfo.ConvertTime(now, tz);
        var targetHour = Math.Clamp(schedule.HourLocal, 0, 23);

        return schedule.Cadence switch
        {
            JobCadence.Hourly => new DateTimeOffset(
                now.Year, now.Month, now.Day, now.Hour, 0, 0, TimeSpan.Zero).AddHours(1),

            JobCadence.Daily => ComputeNextDailyUtc(localNow, targetHour, tz),

            JobCadence.Weekly => ComputeNextWeeklyUtc(localNow, schedule.DayOfWeek ?? DayOfWeek.Monday, targetHour, tz),

            _ => null
        };
    }

    /// <summary>
    /// Determines whether a job should execute during an hourly cron tick.
    /// Guards against duplicate execution within the same scheduled window.
    /// </summary>
    public static bool IsDueNow(JobSchedule schedule, DateTimeOffset? lastRunUtc, DateTimeOffset? nowUtc = null)
    {
        if (!schedule.IsEnabled || schedule.Cadence == JobCadence.Manual)
        {
            return false;
        }

        var now = (nowUtc ?? DateTimeOffset.UtcNow).ToUniversalTime();
        var tz = ResolveTimeZone(schedule.TimeZoneId);
        var localNow = TimeZoneInfo.ConvertTime(now, tz);
        var targetHour = Math.Clamp(schedule.HourLocal, 0, 23);

        switch (schedule.Cadence)
        {
            case JobCadence.Hourly:
                return !lastRunUtc.HasValue || (now - lastRunUtc.Value.ToUniversalTime()) >= TimeSpan.FromMinutes(50);

            case JobCadence.Daily:
                if (localNow.Hour < targetHour)
                {
                    return false;
                }

                if (lastRunUtc.HasValue)
                {
                    var lastLocal = TimeZoneInfo.ConvertTime(lastRunUtc.Value.ToUniversalTime(), tz);
                    if (lastLocal.Date == localNow.Date && lastLocal.Hour >= targetHour)
                    {
                        return false;
                    }
                }

                return true;

            case JobCadence.Weekly:
                var targetDay = schedule.DayOfWeek ?? DayOfWeek.Monday;
                if (localNow.DayOfWeek != targetDay || localNow.Hour < targetHour)
                {
                    return false;
                }

                if (lastRunUtc.HasValue)
                {
                    var lastLocal = TimeZoneInfo.ConvertTime(lastRunUtc.Value.ToUniversalTime(), tz);
                    if (lastLocal.Date == localNow.Date && lastLocal.Hour >= targetHour)
                    {
                        return false;
                    }
                }

                return true;

            default:
                return false;
        }
    }

    private static DateTimeOffset ComputeNextDailyUtc(DateTimeOffset localNow, int targetHour, TimeZoneInfo tz)
    {
        var candidateDate = localNow.Hour < targetHour ? localNow.Date : localNow.Date.AddDays(1);
        return ToUtc(candidateDate.AddHours(targetHour), tz);
    }

    private static DateTimeOffset ComputeNextWeeklyUtc(
        DateTimeOffset localNow,
        DayOfWeek targetDay,
        int targetHour,
        TimeZoneInfo tz)
    {
        var daysAhead = ((int)targetDay - (int)localNow.DayOfWeek + 7) % 7;
        if (daysAhead == 0 && localNow.Hour >= targetHour)
        {
            daysAhead = 7;
        }

        var candidateDate = localNow.Date.AddDays(daysAhead);
        return ToUtc(candidateDate.AddHours(targetHour), tz);
    }

    private static DateTimeOffset ToUtc(DateTime unspecifiedLocal, TimeZoneInfo tz)
    {
        var local = DateTime.SpecifyKind(unspecifiedLocal, DateTimeKind.Unspecified);
        if (tz.IsInvalidTime(local))
        {
            local = local.AddHours(1);
        }

        var offset = tz.GetUtcOffset(local);
        return new DateTimeOffset(local, offset).ToUniversalTime();
    }

    private static TimeZoneInfo? TryFind(string id)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch (TimeZoneNotFoundException)
        {
            return null;
        }
        catch (InvalidTimeZoneException)
        {
            return null;
        }
    }
}
