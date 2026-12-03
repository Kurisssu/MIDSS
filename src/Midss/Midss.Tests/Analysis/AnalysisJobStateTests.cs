using Midss.Core.Entities;

namespace Midss.Tests.Analysis;

public sealed class AnalysisJobStateTests
{
    [Fact]
    public void HappyPath_QueuedRunningCompleted()
    {
        var job = new AIAnalysisJob();
        Assert.IsType<QueuedState>(job.GetState());

        job.Enqueue("hf-1");
        job.Start();
        Assert.IsType<RunningState>(job.GetState());
        Assert.NotNull(job.StartedAtUtc);

        job.Complete(new AnalysisJobResult(2, 0.99m, "[0,0,1,0,0]", 1234));

        Assert.IsType<CompletedState>(job.GetState());
        Assert.Equal(AnalysisJobStatus.Completed, job.Status);
        Assert.Equal((2, 0.99m, "[0,0,1,0,0]", 1234), (job.PredictionClass!.Value, job.Confidence!.Value, job.Probabilities, job.ProcessingTimeMs!.Value));
        Assert.NotNull(job.FinishedAtUtc);
        Assert.Null(job.ErrorMessage);
    }

    [Theory]
    [InlineData(AnalysisJobStatus.Queued)]
    [InlineData(AnalysisJobStatus.Running)]
    public void Cancel_FromActiveStates_IsStoredAsFailedWithReason(string status)
    {
        var job = new AIAnalysisJob { Status = status };

        job.Cancel();

        Assert.Equal(AnalysisJobStatus.Failed, job.Status);
        Assert.Equal(AnalysisJobStatus.CancelledByUser, job.ErrorMessage);
        Assert.IsType<CancelledState>(job.GetState());
    }

    [Fact]
    public void CancelledJob_CannotStartCompleteOrFail()
    {
        var job = new AIAnalysisJob { Status = AnalysisJobStatus.Failed, ErrorMessage = AnalysisJobStatus.CancelledByUser };
        var state = job.GetState();

        Assert.False(state.CanStart);
        Assert.False(state.CanComplete);
        Assert.False(state.CanFail);
        Assert.False(state.CanCancel);
        Assert.True(state.CanDelete);
        Assert.Throws<InvalidOperationException>(() => job.Start());
        Assert.Throws<InvalidOperationException>(() => job.Complete(new AnalysisJobResult(0, 1m, "[1]", 1)));
    }

    [Fact]
    public void FailedJob_CanBeRetriedButNotCancelled()
    {
        var job = new AIAnalysisJob { Status = AnalysisJobStatus.Failed, ErrorMessage = "Orthanc unreachable" };

        Assert.True(job.GetState().CanDelete);
        Assert.Throws<InvalidOperationException>(() => job.Cancel());

        job.Start();

        Assert.Equal(AnalysisJobStatus.Running, job.Status);
    }

    [Fact]
    public void CompletedJob_IsFinal()
    {
        var job = new AIAnalysisJob { Status = AnalysisJobStatus.Completed };
        var state = job.GetState();

        Assert.False(state.CanStart || state.CanCancel || state.CanFail || state.CanComplete);
        Assert.True(state.CanDelete);
        Assert.Throws<InvalidOperationException>(() => job.Cancel());
        Assert.Throws<InvalidOperationException>(() => job.Fail("late error"));
    }

    [Theory]
    [InlineData(AnalysisJobStatus.Queued, false)]
    [InlineData(AnalysisJobStatus.Running, false)]
    [InlineData(AnalysisJobStatus.Completed, true)]
    [InlineData(AnalysisJobStatus.Failed, true)]
    public void CanDelete_MatchesPreviousRule(string status, bool expected)
    {
        Assert.Equal(expected, new AIAnalysisJob { Status = status }.GetState().CanDelete);
    }

    [Fact]
    public void UnknownStatus_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => new AIAnalysisJob { Status = "Paused" }.GetState());
    }
}
