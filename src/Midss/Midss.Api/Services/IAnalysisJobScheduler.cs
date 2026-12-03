namespace Midss.Api.Services
{
    /// <summary>
    /// Invoker of the analysis command: puts a persisted <c>AIAnalysisJob</c> on the
    /// background queue and returns the queue's job id.
    /// </summary>
    public interface IAnalysisJobScheduler
    {
        Task<string> EnqueueAsync(Guid analysisJobId, CancellationToken ct);
    }
}
