namespace Midss.Api.Services
{
    /// <summary>
    /// Invoker of the analysis command: puts a persisted <c>AIAnalysisJob</c> on the
    /// background queue and returns the queue's job id, or takes it off the queue again.
    /// </summary>
    public interface IAnalysisJobScheduler
    {
        Task<string> EnqueueAsync(Guid analysisJobId, CancellationToken ct);

        /// <summary>Removes a queued command; returns false when the queue no longer had it.</summary>
        bool Dequeue(string queueJobId);
    }
}
