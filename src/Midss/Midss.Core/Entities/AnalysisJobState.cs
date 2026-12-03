namespace Midss.Core.Entities;

/// <summary>
/// Values stored in <see cref="AIAnalysisJob.Status"/>. The UI and the API compare against these
/// exact strings, so they are kept as they were before the state classes were introduced.
/// </summary>
public static class AnalysisJobStatus
{
    public const string Queued = "Queued";
    public const string Running = "Running";
    public const string Completed = "Completed";
    public const string Failed = "Failed";

    /// <summary>
    /// A cancelled job is stored as <see cref="Failed"/> with this message, which is what the
    /// UI has always shown for it; <see cref="AnalysisJobState.Of"/> recognises the pair.
    /// </summary>
    public const string CancelledByUser = "Cancelled by user";
}

/// <summary>
/// State (GoF) of an <see cref="AIAnalysisJob"/>. Each concrete state decides which operations
/// are allowed and what they change; an operation that is not allowed in the current state
/// throws instead of silently overwriting the job. The job (the context) delegates to the
/// state returned by <see cref="Of"/>.
/// </summary>
/// <remarks>
/// Transitions: Queued → Running → Completed; Queued/Running → Failed or Cancelled;
/// Failed → Running (Hangfire retry) or Queued (re-run); Running → Running (re-execution after
/// an interrupted run). Completed and Cancelled are final.
/// </remarks>
public abstract class AnalysisJobState
{
    public abstract string Name { get; }

    public virtual bool CanStart => false;

    public virtual bool CanComplete => false;

    public virtual bool CanFail => false;

    public virtual bool CanCancel => false;

    public virtual bool CanDelete => false;

    public static AnalysisJobState Of(AIAnalysisJob job) => job.Status switch
    {
        AnalysisJobStatus.Queued => QueuedState.Instance,
        AnalysisJobStatus.Running => RunningState.Instance,
        AnalysisJobStatus.Completed => CompletedState.Instance,
        AnalysisJobStatus.Failed when job.ErrorMessage == AnalysisJobStatus.CancelledByUser => CancelledState.Instance,
        AnalysisJobStatus.Failed => FailedState.Instance,
        _ => throw new InvalidOperationException($"Unknown analysis job status '{job.Status}'.")
    };

    public virtual void Enqueue(AIAnalysisJob job, string queueJobId) => throw NotAllowed("enqueue");

    public virtual void Start(AIAnalysisJob job) => throw NotAllowed("start");

    public virtual void Complete(AIAnalysisJob job, AnalysisJobResult result) => throw NotAllowed("complete");

    public virtual void Fail(AIAnalysisJob job, string error) => throw NotAllowed("fail");

    public virtual void Cancel(AIAnalysisJob job) => throw NotAllowed("cancel");

    private InvalidOperationException NotAllowed(string operation) =>
        new($"Cannot {operation} an analysis job that is {Name}.");

    // Field changes shared by several states.

    protected static void SetQueued(AIAnalysisJob job, string queueJobId)
    {
        job.HangfireJobId = queueJobId;
        job.Status = AnalysisJobStatus.Queued;
        job.ErrorMessage = null;
        job.StartedAtUtc = null;
        job.FinishedAtUtc = null;
    }

    protected static void SetRunning(AIAnalysisJob job)
    {
        job.Status = AnalysisJobStatus.Running;
        job.StartedAtUtc = DateTime.UtcNow;
    }

    protected static void SetFailed(AIAnalysisJob job, string error)
    {
        job.Status = AnalysisJobStatus.Failed;
        job.ErrorMessage = error;
        job.FinishedAtUtc = DateTime.UtcNow;
    }
}

/// <summary>Outcome of a successful inference, written to the job on completion.</summary>
public sealed record AnalysisJobResult(int PredictionClass, decimal Confidence, string ProbabilitiesJson, int ProcessingTimeMs);

public sealed class QueuedState : AnalysisJobState
{
    public static readonly QueuedState Instance = new();

    public override string Name => "queued";

    public override bool CanStart => true;

    public override bool CanFail => true;

    public override bool CanCancel => true;

    public override void Enqueue(AIAnalysisJob job, string queueJobId) => SetQueued(job, queueJobId);

    public override void Start(AIAnalysisJob job) => SetRunning(job);

    public override void Fail(AIAnalysisJob job, string error) => SetFailed(job, error);

    public override void Cancel(AIAnalysisJob job) => SetFailed(job, AnalysisJobStatus.CancelledByUser);
}

public sealed class RunningState : AnalysisJobState
{
    public static readonly RunningState Instance = new();

    public override string Name => "running";

    // A run interrupted by a server restart is executed again by Hangfire.
    public override bool CanStart => true;

    public override bool CanComplete => true;

    public override bool CanFail => true;

    public override bool CanCancel => true;

    public override void Start(AIAnalysisJob job) => SetRunning(job);

    public override void Complete(AIAnalysisJob job, AnalysisJobResult result)
    {
        job.Status = AnalysisJobStatus.Completed;
        job.PredictionClass = result.PredictionClass;
        job.Confidence = result.Confidence;
        job.Probabilities = result.ProbabilitiesJson;
        job.ProcessingTimeMs = result.ProcessingTimeMs;
        job.FinishedAtUtc = DateTime.UtcNow;
        job.ErrorMessage = null;
    }

    public override void Fail(AIAnalysisJob job, string error) => SetFailed(job, error);

    public override void Cancel(AIAnalysisJob job) => SetFailed(job, AnalysisJobStatus.CancelledByUser);
}

public sealed class CompletedState : AnalysisJobState
{
    public static readonly CompletedState Instance = new();

    public override string Name => "completed";

    public override bool CanDelete => true;
}

public sealed class FailedState : AnalysisJobState
{
    public static readonly FailedState Instance = new();

    public override string Name => "failed";

    // Hangfire retries a failed run ([AutomaticRetry]); the job can also be queued again.
    public override bool CanStart => true;

    public override bool CanFail => true;

    public override bool CanDelete => true;

    public override void Enqueue(AIAnalysisJob job, string queueJobId) => SetQueued(job, queueJobId);

    public override void Start(AIAnalysisJob job) => SetRunning(job);

    public override void Fail(AIAnalysisJob job, string error) => SetFailed(job, error);
}

public sealed class CancelledState : AnalysisJobState
{
    public static readonly CancelledState Instance = new();

    public override string Name => "cancelled";

    public override bool CanDelete => true;
}
