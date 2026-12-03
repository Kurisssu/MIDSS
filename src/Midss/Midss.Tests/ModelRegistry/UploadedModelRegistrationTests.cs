using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Midss.Core.Entities;
using Midss.Infrastructure.ModelRegistry;
using Midss.Tests.TestSupport;

namespace Midss.Tests.ModelRegistry;

public sealed class UploadedModelRegistrationTests
{
    [Fact]
    public async Task RegisterAsync_UploadsArtifactAndSavesModelFromInput()
    {
        using var db = TestDb.Create(new FakeTenantContext());
        var storage = new InMemoryModelStorage();
        var registration = new UploadedModelRegistration(db, storage, NullLogger.Instance, Input("v1"));

        var model = await registration.RegisterAsync(CancellationToken.None);

        var stored = Assert.Single(storage.Uploads);
        Assert.Matches(new Regex(@"^ResNet-18_vv1_[0-9a-f]{32}\.onnx$"), stored);
        Assert.Equal("ONNX", Encoding.ASCII.GetString(storage[stored]));
        Assert.Equal(stored, model.StorageFileName);

        var saved = await db.AIModels.AsNoTracking().SingleAsync();
        Assert.Equal(model.Id, saved.Id);
        Assert.Equal(("retinopathy", "v1", "ResNet-18"), (saved.Task, saved.Version, saved.Name));
        Assert.Equal("OP", saved.TargetModality);
        Assert.Equal("""["No DR","Mild","Moderate","Severe","Proliferative"]""", saved.ClassNames);
        Assert.Equal(("imagenet_norm", 512), (saved.PreprocessingMethod, saved.PreprocessingImageSize));
        Assert.Equal(5, saved.NumClasses);
        // The upload form's NumOutputClasses was never stored by the original endpoint either.
        Assert.Null(saved.NumOutputClasses);
    }

    [Fact]
    public async Task RegisterAsync_DuplicateTaskAndVersion_IsRejectedBeforeUpload()
    {
        using var db = TestDb.Create(new FakeTenantContext());
        db.AIModels.Add(new AIModel { Id = Guid.NewGuid(), Name = "old", Task = "retinopathy", Version = "v1", StorageFileName = "old.onnx" });
        await db.SaveChangesAsync();
        var storage = new InMemoryModelStorage();
        var registration = new UploadedModelRegistration(db, storage, NullLogger.Instance, Input("v1"));

        var ex = await Assert.ThrowsAsync<DuplicateModelException>(() => registration.RegisterAsync(CancellationToken.None));

        Assert.Equal("Model with task 'retinopathy' and version 'v1' already exists", ex.Message);
        Assert.Empty(storage.Uploads);
    }

    private static UploadedModelInput Input(string version) => new(
        Content: new MemoryStream(Encoding.ASCII.GetBytes("ONNX")),
        OriginalFileName: "resnet18.onnx",
        SizeBytes: 4,
        Name: "ResNet-18",
        Description: null,
        Task: "retinopathy",
        Version: version,
        Accuracy: 0.84m,
        IsActive: true,
        NumClasses: 5,
        InputShape: "1,3,512,512",
        TrainingSource: null,
        TargetModality: "OP",
        SupportedRegions: null,
        DetectablePathologies: null,
        ClassNames: """["No DR","Mild","Moderate","Severe","Proliferative"]""",
        ClassSeverities: null,
        ClassRecommendations: null,
        PreprocessingMethod: "imagenet_norm",
        PreprocessingMean: "[0.485,0.456,0.406]",
        PreprocessingStd: "[0.229,0.224,0.225]",
        PreprocessingImageSize: 512,
        OnnxInputSpec: null,
        OnnxOutputSpec: null);
}
