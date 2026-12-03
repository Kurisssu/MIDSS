using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using Microsoft.Extensions.Logging.Abstractions;
using Midss.Api.HangfireJobs;
using Midss.Api.Services;
using Midss.Core.Entities;
using Midss.Tests.TestSupport;

namespace Midss.Tests.Analysis;

public sealed class AIAnalysisJobSchedulerTests
{
    [Fact]
    public async Task EnqueueAsync_QueuesRunCommandAndRecordsQueueId()
    {
        using var db = TestDb.Create(new FakeTenantContext());
        var analysis = new AIAnalysisJob { Id = Guid.NewGuid(), StudyId = Guid.NewGuid(), ModelId = Guid.NewGuid(), Status = "Queued" };
        db.AIAnalysisJobs.Add(analysis);
        await db.SaveChangesAsync();
        var queue = new RecordingJobClient();
        IAnalysisJobScheduler scheduler = new AIAnalysisJobScheduler(queue, db, NullLogger<AIAnalysisJobScheduler>.Instance);

        var queueId = await scheduler.EnqueueAsync(analysis.Id, CancellationToken.None);

        Assert.Equal("hf-1", queueId);
        var command = Assert.Single(queue.Created);
        Assert.Equal(typeof(AIAnalysisHangfireJob), command.Type);
        Assert.Equal(nameof(AIAnalysisHangfireJob.RunAsync), command.Method.Name);
        Assert.Equal(analysis.Id, command.Args[0]);
        Assert.Equal("hf-1", analysis.HangfireJobId);
        Assert.Equal("Queued", analysis.Status);
    }

    [Fact]
    public async Task EnqueueAsync_UnknownJob_Throws()
    {
        using var db = TestDb.Create(new FakeTenantContext());
        var scheduler = new AIAnalysisJobScheduler(new RecordingJobClient(), db, NullLogger<AIAnalysisJobScheduler>.Instance);

        await Assert.ThrowsAsync<InvalidOperationException>(() => scheduler.EnqueueAsync(Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public void Dequeue_MovesTheQueuedCommandToDeleted()
    {
        using var db = TestDb.Create(new FakeTenantContext());
        var queue = new RecordingJobClient();
        IAnalysisJobScheduler scheduler = new AIAnalysisJobScheduler(queue, db, NullLogger<AIAnalysisJobScheduler>.Instance);

        Assert.True(scheduler.Dequeue("hf-7"));

        var (jobId, state) = Assert.Single(queue.StateChanges);
        Assert.Equal("hf-7", jobId);
        Assert.IsType<DeletedState>(state);
    }

    /// <summary>Hangfire client that records the command objects instead of persisting them.</summary>
    private sealed class RecordingJobClient : IBackgroundJobClient
    {
        public List<Job> Created { get; } = [];

        public List<(string JobId, IState State)> StateChanges { get; } = [];

        public string Create(Job job, IState state)
        {
            Created.Add(job);
            return $"hf-{Created.Count}";
        }

        public bool ChangeState(string jobId, IState state, string expectedState)
        {
            StateChanges.Add((jobId, state));
            return true;
        }
    }
}
