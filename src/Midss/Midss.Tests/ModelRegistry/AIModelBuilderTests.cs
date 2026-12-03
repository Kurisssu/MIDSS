using Midss.Infrastructure.ModelRegistry;

namespace Midss.Tests.ModelRegistry;

public sealed class AIModelBuilderTests
{
    [Fact]
    public void Build_SetsEveryGroupOfFields()
    {
        var before = DateTime.UtcNow;

        var model = new AIModelBuilder()
            .ForTask("retinopathy", "v2")
            .Named("ResNet-18", "fundus")
            .WithArtifact("resnet.onnx")
            .WithAccuracy(0.84m)
            .Active(true)
            .WithTrainingSource("aptos2019")
            .WithShape(5, "1,3,512,512")
            .WithOutputClasses(5)
            .ForModality("OP")
            .WithClinicalMetadata("retina", "DR")
            .WithClasses("""["No DR"]""", """["none"]""", """["yearly"]""")
            .WithPreprocessing("imagenet_norm", 512, "[0.485,0.456,0.406]", "[0.229,0.224,0.225]")
            .WithOnnxSpecs("in", "out")
            .Build();

        Assert.NotEqual(Guid.Empty, model.Id);
        Assert.Equal(("retinopathy", "v2"), (model.Task, model.Version));
        Assert.Equal(("ResNet-18", "fundus"), (model.Name, model.Description));
        Assert.Equal("resnet.onnx", model.StorageFileName);
        Assert.Equal(0.84m, model.Accuracy);
        Assert.True(model.IsActive);
        Assert.Equal("aptos2019", model.TrainingSource);
        Assert.Equal((5, "1,3,512,512", 5), (model.NumClasses, model.InputShape, model.NumOutputClasses));
        Assert.Equal("OP", model.TargetModality);
        Assert.Equal(("retina", "DR"), (model.SupportedRegions, model.DetectablePathologies));
        Assert.Equal("""["No DR"]""", model.ClassNames);
        Assert.Equal(("imagenet_norm", 512), (model.PreprocessingMethod, model.PreprocessingImageSize));
        Assert.Equal(("in", "out"), (model.OnnxInputSpec, model.OnnxOutputSpec));
        Assert.InRange(model.CreatedAt, before, DateTime.UtcNow);
    }

    [Fact]
    public void Build_WithoutArtifact_Throws()
    {
        var builder = new AIModelBuilder().ForTask("retinopathy", "v1").Named("no file", null);

        Assert.Throws<InvalidOperationException>(() => builder.Build());
    }

    [Fact]
    public void Build_DefaultsMatchAnInactiveModelWithoutMetadata()
    {
        var model = new AIModelBuilder().ForTask("t", "v").WithArtifact("f.onnx").Build();

        Assert.False(model.IsActive);
        Assert.Null(model.Accuracy);
        Assert.Null(model.ClassNames);
        Assert.Null(model.OnnxInputSpec);
    }
}
