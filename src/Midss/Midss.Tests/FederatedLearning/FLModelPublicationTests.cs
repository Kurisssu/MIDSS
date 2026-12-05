using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Midss.Core.Entities;
using Midss.Core.Options;
using Midss.Infrastructure.Services;
using Midss.Tests.TestSupport;

namespace Midss.Tests.FederatedLearning;

/// <summary>
/// Characterisation of "a completed FL session is published to the model registry", driven
/// through the public monitor entry point with a fake control plane.
/// </summary>
public sealed class FLModelPublicationTests
{
    private const string Mean = "[0.485, 0.456, 0.406]";
    private const string Std = "[0.229, 0.224, 0.225]";
    private static readonly byte[] ArtifactBytes = Encoding.ASCII.GetBytes("ONNX-BYTES");

    [Fact]
    public async Task CompletedSession_PublishesArtifactAndNewRegistryEntry()
    {
        using var db = TestDb.Create(new FakeTenantContext());
        var session = await SeedRunningSessionAsync(db);
        var storage = new InMemoryModelStorage();
        var service = CreateService(db, storage, session);

        var refreshed = await service.RefreshRunningSessionsAsync(CancellationToken.None);

        Assert.Equal(1, refreshed);
        var storagePath = $"fl/{session.Id:N}/global.onnx";
        Assert.Equal(ArtifactBytes, storage[storagePath]);
        var stored = await db.FLSessions.AsNoTracking().SingleAsync(s => s.Id == session.Id);
        Assert.Equal(FLSessionStatus.Completed, stored.Status);
        Assert.Equal(storagePath, stored.OutputModelPath);

        var model = await db.AIModels.AsNoTracking().SingleAsync(m => m.Version == $"fl_{session.Id:N}");
        Assert.Equal("retinopathy", model.Task);
        Assert.Equal($"retinopathy FL {session.CreatedAtUtc:yyyyMMdd_HHmm}", model.Name);
        Assert.Equal($"Federated model generated from FL session {session.Id}.", model.Description);
        Assert.Equal(storagePath, model.StorageFileName);
        Assert.Equal(0.81m, model.Accuracy);
        Assert.False(model.IsActive);
        Assert.Equal("federated_learning", model.TrainingSource);
        Assert.Equal("OP", model.TargetModality);
        Assert.Equal(5, model.NumClasses);
        Assert.Equal(5, model.NumOutputClasses);
        Assert.Null(model.InputShape);
        Assert.Equal("imagenet_norm", model.PreprocessingMethod);
        Assert.Equal(64, model.PreprocessingImageSize);
        Assert.Equal(Mean, model.PreprocessingMean);
        Assert.Equal(Std, model.PreprocessingStd);
        Assert.Equal("""[{"name":"input","shape":[1,3,64,64],"dtype":"float32"}]""", model.OnnxInputSpec);
        Assert.Equal("""[{"name":"logits","shape":[1,5],"dtype":"float32"}]""", model.OnnxOutputSpec);

        // The inference engine must be able to read what was registered.
        Assert.Equal([1L, 3L, 64L, 64L], Assert.Single(OnnxTensorSpecHandler.ParseSpecFromJson(model.OnnxInputSpec)).Shape);
        Assert.Equal([1L, 5L], Assert.Single(OnnxTensorSpecHandler.ParseSpecFromJson(model.OnnxOutputSpec)).Shape);
    }

    [Fact]
    public async Task CompletedSession_WithExistingRegistryEntry_UpdatesItInPlace()
    {
        using var db = TestDb.Create(new FakeTenantContext());
        var session = await SeedRunningSessionAsync(db);
        db.AIModels.Add(new AIModel
        {
            Id = Guid.NewGuid(),
            Name = "kept name",
            Task = "retinopathy",
            Version = $"fl_{session.Id:N}",
            StorageFileName = "old.onnx",
            Accuracy = 0.5m,
            IsActive = true,
            TrainingSource = "manual",
            PreprocessingMethod = "minmax",
            PreprocessingImageSize = 128
        });
        await db.SaveChangesAsync();
        var service = CreateService(db, new InMemoryModelStorage(), session);

        await service.RefreshRunningSessionsAsync(CancellationToken.None);

        var model = await db.AIModels.AsNoTracking().SingleAsync(m => m.Version == $"fl_{session.Id:N}");
        Assert.Equal("kept name", model.Name);
        Assert.Equal($"fl/{session.Id:N}/global.onnx", model.StorageFileName);
        Assert.Equal(0.81m, model.Accuracy);
        Assert.True(model.IsActive);
        Assert.Equal("federated_learning", model.TrainingSource);
        Assert.Equal("OP", model.TargetModality);
        Assert.Equal(5, model.NumClasses);
        Assert.Equal(5, model.NumOutputClasses);
        Assert.Equal("minmax", model.PreprocessingMethod);
        Assert.Equal(128, model.PreprocessingImageSize);
        Assert.Equal(Mean, model.PreprocessingMean);
        Assert.Equal("""[{"name":"input","shape":[1,3,64,64],"dtype":"float32"}]""", model.OnnxInputSpec);
        Assert.Equal(2, await db.AIModels.CountAsync());
    }

    private static async Task<FLSession> SeedRunningSessionAsync(Midss.Infrastructure.Data.AppDbContext db)
    {
        var session = new FLSession
        {
            ModelKey = "retinopathy",
            Status = FLSessionStatus.Running,
            ExternalSessionId = "ext-1",
            TotalRounds = 3,
            CreatedAtUtc = new DateTime(2026, 12, 1, 9, 30, 0, DateTimeKind.Utc)
        };
        db.FLSessions.Add(session);
        db.AIModels.Add(new AIModel
        {
            Id = Guid.NewGuid(),
            Name = "uploaded",
            Task = "retinopathy",
            Version = "v1",
            StorageFileName = "uploaded.onnx",
            TargetModality = "OP",
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        return session;
    }

    private static FLOrchestrationService CreateService(
        Midss.Infrastructure.Data.AppDbContext db,
        InMemoryModelStorage storage,
        FLSession session)
    {
        var controlPlane = new RecordingHttpClientFactory
        {
            BaseAddress = new Uri("http://control-plane.test/"),
            Respond = request => request.RequestUri!.AbsolutePath switch
            {
                "/sessions/ext-1" => Json(CompletedStatusJson()),
                "/sessions/ext-1/artifact" => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(ArtifactBytes) },
                _ => new HttpResponseMessage(HttpStatusCode.NotFound)
            }
        };
        var options = Options.Create(new FederatedLearningOptions
        {
            OutputNumClasses = 5,
            OutputImageSize = 64,
            OutputPreprocessingMean = Mean,
            OutputPreprocessingStd = Std
        });
        return new FLOrchestrationService(db, NullLogger<FLOrchestrationService>.Instance, controlPlane, storage, options);
    }

    private static HttpResponseMessage Json(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static string CompletedStatusJson() => """
        {
          "session_id": "ext-1", "model_key": "retinopathy", "architecture": "resnet18",
          "status": "completed", "total_rounds": 3, "current_round": 3,
          "started_at_utc": "2026-12-01T10:00:00Z", "finished_at_utc": "2026-12-01T11:00:00Z",
          "last_error": null, "output_model_path": "fl-models/ext-1/global.onnx",
          "output_model_sha256": null, "output_model_size_bytes": null,
          "output_model_num_classes": 5, "output_model_image_size": 64,
          "rounds": [ { "round_number": 3, "aggregated_loss": 0.5, "aggregated_accuracy": 0.81,
                        "aggregated_macro_f1": 0.7, "completed_at_utc": "2026-12-01T11:00:00Z", "client_updates": [] } ],
          "participants": []
        }
        """;
}
