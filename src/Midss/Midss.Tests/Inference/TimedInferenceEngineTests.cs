using Microsoft.Extensions.Logging;
using Midss.Core.Entities;
using Midss.Core.Services;
using Midss.Infrastructure.Services;
using Midss.Tests.TestSupport;

namespace Midss.Tests.Inference;

public sealed class TimedInferenceEngineTests
{
    [Fact]
    public async Task RunAsync_ReturnsInnerResultUnchangedAndLogsTiming()
    {
        var expected = new InferenceOutput(2, 0.97m, [0.01f, 0.01f, 0.97f, 0.005f, 0.005f]);
        var inner = new FixedEngine(expected);
        var logger = new ListLogger<TimedInferenceEngine>();
        var engine = new TimedInferenceEngine(inner, logger);
        var model = new AIModel { Name = "Retinopathy", Version = "v1" };

        var output = await engine.RunAsync(Stream.Null, new InferenceInput([0f], [1]), model);

        Assert.Same(expected, output);
        Assert.Equal(1, inner.Calls);
        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Contains("Retinopathy", entry.Message);
        Assert.Contains("class 2", entry.Message);
    }

    [Fact]
    public async Task RunAsync_InnerFailure_PropagatesWithoutLogging()
    {
        var logger = new ListLogger<TimedInferenceEngine>();
        var engine = new TimedInferenceEngine(new FixedEngine(null), logger);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            engine.RunAsync(Stream.Null, new InferenceInput([0f], [1]), new AIModel()));
        Assert.Empty(logger.Entries);
    }

    private sealed class FixedEngine(InferenceOutput? output) : IInferenceEngine
    {
        public int Calls { get; private set; }

        public Task<InferenceOutput> RunAsync(Stream modelStream, InferenceInput input, AIModel model, CancellationToken cancellationToken = default)
        {
            Calls++;
            return output is null
                ? Task.FromException<InferenceOutput>(new InvalidOperationException("engine failed"))
                : Task.FromResult(output);
        }
    }
}
