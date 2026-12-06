using System.Text.Json;
using KiteKey.Hosting.Jobs;

namespace KiteKey.Tests;

public class ScheduledJobsTests
{
    [Fact]
    public void ComputeNextRunUtc_Daily_BeforeTargetHour_ReturnsToday()
    {
        var schedule = new JobSchedule(true, JobCadence.Daily, null, 7, "America/New_York");
        // 2026-12-06 10:30 UTC == 05:30 EST (before 07:00 EST)
        var nowUtc = new DateTimeOffset(2026, 12, 6, 10, 30, 0, TimeSpan.Zero);

        var next = JobScheduleCalculator.ComputeNextRunUtc(schedule, nowUtc);

        Assert.Equal(new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero), next);
    }

    [Fact]
    public void ComputeNextRunUtc_Daily_AtOrAfterTargetHour_ReturnsTomorrow()
    {
        var schedule = new JobSchedule(true, JobCadence.Daily, null, 7, "America/New_York");
        // 2026-12-06 12:00 UTC == 07:00 EST
        var nowUtc = new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

        var next = JobScheduleCalculator.ComputeNextRunUtc(schedule, nowUtc);

        Assert.Equal(new DateTimeOffset(2026, 12, 7, 12, 0, 0, TimeSpan.Zero), next);
    }

    [Fact]
    public void ComputeNextRunUtc_Weekly_ReturnsNextMatchingDayAndHour()
    {
        var schedule = new JobSchedule(true, JobCadence.Weekly, DayOfWeek.Saturday, 8, "America/New_York");
        // Sunday 2026-12-06 15:00 UTC == 10:00 EST -> next Saturday is 2026-12-12 08:00 EST (13:00 UTC)
        var nowUtc = new DateTimeOffset(2026, 12, 6, 15, 0, 0, TimeSpan.Zero);

        var next = JobScheduleCalculator.ComputeNextRunUtc(schedule, nowUtc);

        Assert.Equal(new DateTimeOffset(2026, 12, 12, 13, 0, 0, TimeSpan.Zero), next);
    }

    [Fact]
    public void IsDueNow_Daily_RespectsWindowAndPreventsDuplicateSameDay()
    {
        var schedule = new JobSchedule(true, JobCadence.Daily, null, 7, "America/New_York");
        var beforeHour = new DateTimeOffset(2026, 12, 6, 11, 59, 0, TimeSpan.Zero); // 06:59 EST
        var atHour = new DateTimeOffset(2026, 12, 6, 12, 5, 0, TimeSpan.Zero); // 07:05 EST
        var laterSameDay = new DateTimeOffset(2026, 12, 6, 14, 0, 0, TimeSpan.Zero); // 09:00 EST

        Assert.False(JobScheduleCalculator.IsDueNow(schedule, null, beforeHour));
        Assert.True(JobScheduleCalculator.IsDueNow(schedule, null, atHour));
        Assert.False(JobScheduleCalculator.IsDueNow(schedule, atHour, laterSameDay));
    }

    [Fact]
    public void ScheduledJobDescriptor_SerializesEnumsAsStrings()
    {
        var descriptor = new ScheduledJobDescriptor(
            Id: "property-watch:3462-linwood-ave",
            AppKey: "jobs",
            AppName: "Jobs & Watchers",
            Name: "3462 Linwood Ave Watcher",
            Description: "Checks permits, code enforcement, and transfers daily.",
            Category: "Property Watch",
            AppUrl: "/jobs",
            CanEditSchedule: true,
            CanTriggerNow: true,
            Schedule: new JobSchedule(true, JobCadence.Daily, null, 7, "America/New_York"),
            NextRunAt: new DateTimeOffset(2026, 12, 7, 12, 0, 0, TimeSpan.Zero),
            LastRun: new JobRunSummary("run-1", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, JobRunStatus.Changed, "1 new event", true),
            RecentRuns: []);

        var json = JsonSerializer.Serialize(descriptor);
        Assert.Contains("\"Daily\"", json);
        Assert.Contains("\"Changed\"", json);

        var roundTrip = JsonSerializer.Deserialize<ScheduledJobDescriptor>(json);
        Assert.NotNull(roundTrip);
        Assert.Equal(JobCadence.Daily, roundTrip!.Schedule.Cadence);
        Assert.Equal(JobRunStatus.Changed, roundTrip.LastRun!.Status);
    }
}
