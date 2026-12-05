using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Midss.Infrastructure.Services;

namespace Midss.Tests.Inference;

public sealed class OnnxTensorSpecHandlerTests
{
    [Fact]
    public void Softmax_ReturnsProbabilitiesThatSumToOneAndKeepTheArgmax()
    {
        var probabilities = OnnxTensorSpecHandler.Softmax([1f, 3f, 2f]);

        Assert.Equal(1.0, probabilities.Sum(), precision: 5);
        Assert.Equal(1, Array.IndexOf(probabilities, probabilities.Max()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    public void ParseSpecFromJson_InvalidOrMissing_ReturnsEmptyList(string? json)
    {
        Assert.Empty(OnnxTensorSpecHandler.ParseSpecFromJson(json));
    }

    [Fact]
    public void ParseSpecFromJson_ValidArray_ReadsNameAndShape()
    {
        var specs = OnnxTensorSpecHandler.ParseSpecFromJson("""[{"Name":"input","Shape":[1,3,512,512],"DataType":"float32"}]""");

        var spec = Assert.Single(specs);
        Assert.Equal("input", spec.Name);
        Assert.Equal([1L, 3L, 512L, 512L], spec.Shape);
    }

    [Fact]
    public void ParseSpecFromJson_LowerCaseKeys_ReadsNameAndShape()
    {
        // The documented format, and the one federated models are registered with.
        var specs = OnnxTensorSpecHandler.ParseSpecFromJson("""[{"name":"input","shape":[1,3,64,64],"dtype":"float32"}]""");

        var spec = Assert.Single(specs);
        Assert.Equal("input", spec.Name);
        Assert.Equal([1L, 3L, 64L, 64L], spec.Shape);
        OnnxTensorSpecHandler.ValidateInputShape(new DenseTensor<float>([1, 3, 64, 64]), spec, "model");
    }

    [Fact]
    public void ValidateInputShape_DynamicDimension_IsAccepted()
    {
        var tensor = new DenseTensor<float>([2, 3, 4, 4]);
        var spec = new OnnxTensorSpecHandler.TensorSpec { Name = "input", Shape = [-1, 3, 4, 4] };

        OnnxTensorSpecHandler.ValidateInputShape(tensor, spec, "model");
    }

    [Fact]
    public void ValidateInputShape_WrongDimension_Throws()
    {
        var tensor = new DenseTensor<float>([1, 3, 4, 4]);
        var spec = new OnnxTensorSpecHandler.TensorSpec { Name = "input", Shape = [1, 3, 8, 8] };

        Assert.Throws<InvalidOperationException>(() => OnnxTensorSpecHandler.ValidateInputShape(tensor, spec, "model"));
    }

    [Fact]
    public void ExtractOutputs_Logits_ReturnsSoftmaxAndArgmax()
    {
        var logits = new DenseTensor<float>(new float[] { 0.1f, 2.5f, 0.3f, -1f, 0f }, [1, 5]);
        var results = new[] { NamedOnnxValue.CreateFromTensor("output", logits) };

        var (predictionClass, probabilities) = OnnxTensorSpecHandler.ExtractOutputs(results, [], "model");

        Assert.Equal(1, predictionClass);
        Assert.Equal(5, probabilities.Length);
        Assert.Equal(1.0, probabilities.Sum(), precision: 5);
    }
}
