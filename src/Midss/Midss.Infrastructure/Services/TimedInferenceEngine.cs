using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Midss.Core.Entities;
using Midss.Core.Services;

namespace Midss.Infrastructure.Services;

/// <summary>
/// Decorator (GoF) for <see cref="IInferenceEngine"/>: wraps any engine (in production the
/// <see cref="OnnxInferenceEngine"/> adapter) and adds per-call timing and logging without
/// changing the result. The job only records its total time, so this is where the cost of
/// the model execution itself, frame by frame, becomes visible.
/// </summary>
public sealed class TimedInferenceEngine : IInferenceEngine
{
    private readonly IInferenceEngine _engine;
    private readonly ILogger<TimedInferenceEngine> _logger;

    public TimedInferenceEngine(IInferenceEngine engine, ILogger<TimedInferenceEngine> logger)
    {
        _engine = engine;
        _logger = logger;
    }

    public async Task<InferenceOutput> RunAsync(
        Stream modelStream,
        InferenceInput input,
        AIModel model,
        CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();
        var output = await _engine.RunAsync(modelStream, input, model, cancellationToken);
        stopwatch.Stop();

        _logger.LogInformation(
            "Inference frame on model {ModelName} ({ModelVersion}): class {PredictionClass} ({Confidence:P2}) in {ElapsedMs} ms",
            model.Name, model.Version, output.PredictionClass, output.Confidence, stopwatch.ElapsedMilliseconds);

        return output;
    }
}
