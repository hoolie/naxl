namespace Naxl.Core;

/// <summary>
/// A lightweight snapshot of scheduler state for diagnostics and tracing.
/// </summary>
public sealed record FetchSchedulerSnapshot(
    string Phase,
    int RunnableJobs,
    int WaitingCells,
    int PendingRequests);
