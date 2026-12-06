using System.Text.Json.Serialization;

namespace KiteKey.Hosting.Jobs;

/// <summary>Standard header and route constants for federated scheduled job endpoints.</summary>
public static class JobFederationConstants
{
    public const string CronSecretHeader = "X-Cron-Secret";
    public const string InternalJobsRoute = "/api/internal/jobs";
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum JobCadence
{
    Hourly,
    Daily,
    Weekly,
    Manual
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum JobRunStatus
{
    Idle,
    Running,
    Succeeded,
    Changed,
    Failed
}

/// <summary>Declarative schedule configuration for a recurring automation.</summary>
public sealed record JobSchedule(
    bool IsEnabled,
    JobCadence Cadence,
    DayOfWeek? DayOfWeek,
    int HourLocal,
    string TimeZoneId,
    string? CronExpression = null);

/// <summary>Summary of a single job execution.</summary>
public sealed record JobRunSummary(
    string? RunId,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt,
    JobRunStatus Status,
    string? Summary = null,
    bool HasChanges = false,
    string? ErrorMessage = null);

/// <summary>Federated metadata, schedule, and recent run history for a scheduled job.</summary>
public sealed record ScheduledJobDescriptor(
    string Id,
    string AppKey,
    string AppName,
    string Name,
    string Description,
    string Category,
    string? AppUrl,
    bool CanEditSchedule,
    bool CanTriggerNow,
    JobSchedule Schedule,
    DateTimeOffset? NextRunAt,
    JobRunSummary? LastRun,
    IReadOnlyList<JobRunSummary> RecentRuns);

/// <summary>Payload to update a job's schedule from a central scheduler or app UI.</summary>
public sealed record UpdateJobScheduleRequest(
    bool IsEnabled,
    JobCadence Cadence,
    DayOfWeek? DayOfWeek,
    int HourLocal,
    string TimeZoneId);

/// <summary>Result of triggering an on-demand job execution.</summary>
public sealed record TriggerJobResponse(
    bool Accepted,
    string? RunId = null,
    string? Message = null,
    JobRunSummary? Run = null);
