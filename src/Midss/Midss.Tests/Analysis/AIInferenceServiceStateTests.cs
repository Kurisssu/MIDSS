using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Midss.Core.Entities;
using Midss.Core.Services;
using Midss.Infrastructure.Orthanc;
using Midss.Infrastructure.Services;
using Midss.Tests.TestSupport;

namespace Midss.Tests.Analysis;

/// <summary>The analysis job state decides whether a dequeued job is allowed to run at all.</summary>
public sealed class AIInferenceServiceStateTests
{
    [Theory]
    [InlineData(AnalysisJobStatus.Failed, AnalysisJobStatus.CancelledByUser)]
    [InlineData(AnalysisJobStatus.Completed, null)]
    public async Task ExecuteAnalysisJobAsync_FinalJob_IsSkippedWithoutTouchingStorage(string status, string? error)
    {
        using var db = TestDb.Create(new FakeTenantContext());
        var job = await SeedJobAsync(db, status, error);
        var storage = new InMemoryModelStorage(); // empty: any download would throw
        var service = new AIInferenceService(
            db,
            new NeverCalledEngine(),
            storage,
            new OrthancClientFactory(db, new RecordingHttpClientFactory { Unreachable = true }, new FakeTenantContext()),
            NullLogger<AIInferenceService>.Instance);

        await service.ExecuteAnalysisJobAsync(job.Id, CancellationToken.None);

        var stored = await db.AIAnalysisJobs.AsNoTracking().SingleAsync();
        Assert.Equal(status, stored.Status);
        Assert.Equal(error, stored.ErrorMessage);
        Assert.Null(stored.StartedAtUtc);
    }

    private static async Task<AIAnalysisJob> SeedJobAsync(Midss.Infrastructure.Data.AppDbContext db, string status, string? error)
    {
        var study = new ImagingStudy { Id = Guid.NewGuid(), OrthancStudyId = "s1", InstitutionId = Guid.NewGuid() };
        var model = new AIModel { Id = Guid.NewGuid(), Name = "m", Task = "t", Version = "v", StorageFileName = "m.onnx" };
        var job = new AIAnalysisJob { Id = Guid.NewGuid(), StudyId = study.Id, ModelId = model.Id, Status = status, ErrorMessage = error };
        db.ImagingStudies.Add(study);
        db.AIModels.Add(model);
        db.AIAnalysisJobs.Add(job);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        return job;
    }

    private sealed class NeverCalledEngine : IInferenceEngine
    {
        public Task<InferenceOutput> RunAsync(Stream modelStream, InferenceInput input, AIModel model, CancellationToken cancellationToken = default) =>
            throw new Xunit.Sdk.XunitException("A final job must not reach the inference engine.");
    }
}
