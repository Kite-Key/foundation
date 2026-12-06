namespace KiteKey.Hosting.Jobs;

/// <summary>
/// Implemented by applications that expose scheduled jobs to a central jobs dashboard
/// without modifying their own domain-specific UI.
/// </summary>
public interface IScheduledJobProvider
{
    Task<IReadOnlyList<ScheduledJobDescriptor>> GetJobsAsync(CancellationToken ct = default);

    Task<ScheduledJobDescriptor?> UpdateScheduleAsync(
        string jobId,
        UpdateJobScheduleRequest request,
        CancellationToken ct = default);

    Task<TriggerJobResponse?> TriggerAsync(string jobId, CancellationToken ct = default);
}
