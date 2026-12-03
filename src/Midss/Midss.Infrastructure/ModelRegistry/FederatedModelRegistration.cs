using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Midss.Core.Entities;
using Midss.Core.Options;
using Midss.Core.Services;
using Midss.Infrastructure.Data;

namespace Midss.Infrastructure.ModelRegistry;

/// <summary>What the FL control plane reports about a finished session's global model.</summary>
public sealed record FederatedModelArtifactInfo(
    string? Sha256,
    long? SizeBytes,
    int? NumClasses,
    int? ImageSize);

/// <summary>
/// Registration of the global model of a completed FL session. The artifact is fetched from
/// the control plane (when it is still only a placeholder path there), checked against the
/// reported SHA-256 / size and copied to model storage. An existing registry entry for the same
/// session is refreshed instead of rejected, and saving is left to the caller, which owns the
/// unit of work (and its concurrency retries).
/// </summary>
public sealed class FederatedModelRegistration : ModelRegistration
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly FederatedLearningOptions _options;
    private readonly FLSession _session;
    private readonly FederatedModelArtifactInfo _artifact;
    private readonly int _outputNumClasses;
    private readonly int _outputImageSize;

    public FederatedModelRegistration(
        AppDbContext db,
        IModelStorageService storage,
        ILogger logger,
        IHttpClientFactory httpClientFactory,
        FederatedLearningOptions options,
        FLSession session,
        FederatedModelArtifactInfo artifact)
        : base(db, storage, logger)
    {
        _httpClientFactory = httpClientFactory;
        _options = options;
        _session = session;
        _artifact = artifact;
        _outputNumClasses = artifact.NumClasses.GetValueOrDefault(options.OutputNumClasses);
        _outputImageSize = artifact.ImageSize.GetValueOrDefault(options.OutputImageSize);
    }

    protected override string ModelTask => Truncate(_session.ModelKey.Trim(), 100);

    protected override string ModelVersion => $"fl_{_session.Id:N}";

    protected override bool UpdatesExistingModel => true;

    private decimal? LatestRoundAccuracy => _session.Rounds
        .OrderByDescending(r => r.RoundNumber)
        .Select(r => r.AggregatedAccuracy)
        .FirstOrDefault();

    protected override async Task<string> StoreArtifactAsync(CancellationToken cancellationToken)
    {
        if (IsExternalPlaceholderModelPath(_session.OutputModelPath))
        {
            _session.OutputModelPath = await EnsureModelArtifactUploadedAsync(
                _session.ExternalSessionId!,
                _artifact.Sha256,
                _artifact.SizeBytes,
                cancellationToken);
        }

        return Truncate(_session.OutputModelPath!, 500);
    }

    protected override async Task UpdateExistingAsync(AIModel existing, string storageFileName, CancellationToken cancellationToken)
    {
        existing.StorageFileName = storageFileName;
        existing.Accuracy = LatestRoundAccuracy ?? existing.Accuracy;
        existing.TrainingSource = "federated_learning";
        existing.TargetModality ??= await ResolveDefaultModalityForTaskAsync(ModelTask, cancellationToken);
        existing.NumClasses ??= _outputNumClasses;
        existing.NumOutputClasses ??= _outputNumClasses;
        existing.PreprocessingImageSize ??= _outputImageSize;
        existing.PreprocessingMean ??= _options.OutputPreprocessingMean;
        existing.PreprocessingStd ??= _options.OutputPreprocessingStd;
        existing.OnnxInputSpec ??= BuildOnnxInputSpecJson(_outputImageSize);
        existing.OnnxOutputSpec ??= BuildOnnxOutputSpecJson(_outputNumClasses);
    }

    protected override async Task<AIModel> CreateModelAsync(AIModelBuilder builder, CancellationToken cancellationToken)
    {
        var defaultModality = await ResolveDefaultModalityForTaskAsync(ModelTask, cancellationToken);

        return builder
            .Named(
                Truncate($"{ModelTask} FL {_session.CreatedAtUtc:yyyyMMdd_HHmm}", 256),
                $"Federated model generated from FL session {_session.Id}.")
            .WithAccuracy(LatestRoundAccuracy)
            .Active(false)
            .WithTrainingSource("federated_learning")
            .ForModality(defaultModality)
            .WithShape(_outputNumClasses, inputShape: null)
            .WithOutputClasses(_outputNumClasses)
            .WithPreprocessing("imagenet_norm", _outputImageSize, _options.OutputPreprocessingMean, _options.OutputPreprocessingStd)
            .WithOnnxSpecs(BuildOnnxInputSpecJson(_outputImageSize), BuildOnnxOutputSpecJson(_outputNumClasses))
            .Build();
    }

    // The FL monitor saves the whole session refresh (rounds, participants, registry) at once.
    protected override Task SaveAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    protected override void OnRegistered(AIModel model) =>
        Logger.LogInformation(
            "Published FL output to model registry: ModelId={ModelId}, SessionId={SessionId}, Task={Task}, Version={Version}",
            model.Id,
            _session.Id,
            model.Task,
            model.Version);

    private async Task<string> EnsureModelArtifactUploadedAsync(
        string externalSessionId,
        string? expectedSha256,
        long? expectedSizeBytes,
        CancellationToken cancellationToken)
    {
        var storageFileName = $"fl/{_session.Id:N}/global.onnx";
        var expectedHash = NormalizeSha256(expectedSha256);
        if (!await Storage.ModelExistsAsync(storageFileName, cancellationToken))
        {
            var artifact = await DownloadExternalModelArtifactAsync(externalSessionId, cancellationToken);
            ValidateArtifactMetadata(artifact.Bytes, artifact.Sha256, artifact.SizeBytes, expectedHash, expectedSizeBytes, _session.Id);
            await using var stream = new MemoryStream(artifact.Bytes, writable: false);
            await Storage.UploadModelAsync(storageFileName, stream, "application/octet-stream", cancellationToken);

            var existsAfterUpload = await Storage.ModelExistsAsync(storageFileName, cancellationToken);
            if (!existsAfterUpload)
            {
                throw new InvalidOperationException(
                    $"FL model artifact upload failed for session {_session.Id}. Object {storageFileName} not found after upload.");
            }
        }
        else if (expectedHash is not null || expectedSizeBytes.HasValue)
        {
            await using var existingStream = await Storage.DownloadModelAsync(storageFileName, cancellationToken);
            if (expectedSizeBytes.HasValue && existingStream.CanSeek && existingStream.Length != expectedSizeBytes.Value)
            {
                throw new InvalidOperationException(
                    $"Stored FL model artifact size mismatch for session {_session.Id}. " +
                    $"Expected {expectedSizeBytes.Value}, got {existingStream.Length}.");
            }
            var actualHash = await ComputeSha256HexAsync(existingStream, cancellationToken);
            if (expectedHash is not null && !string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"Stored FL model artifact hash mismatch for session {_session.Id}. " +
                    $"Expected {expectedHash}, got {actualHash}.");
            }
        }

        return storageFileName;
    }

    private async Task<ExternalArtifactPayload> DownloadExternalModelArtifactAsync(
        string externalSessionId,
        CancellationToken cancellationToken)
    {
        var client = _httpClientFactory.CreateClient(FederatedLearningOptions.ControlPlaneHttpClientName);
        var response = await client.GetAsync($"sessions/{externalSessionId}/artifact", cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new InvalidOperationException(
                $"FL artifact download failed: {(int)response.StatusCode} {response.ReasonPhrase}. {body}");
        }

        var artifactBytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        var headerSha = response.Headers.TryGetValues("X-Artifact-Sha256", out var shaValues)
            ? shaValues.FirstOrDefault()
            : null;
        var headerSize = response.Headers.TryGetValues("X-Artifact-Size", out var sizeValues)
            && long.TryParse(sizeValues.FirstOrDefault(), out var parsedSize)
            ? parsedSize
            : (long?)null;

        return new ExternalArtifactPayload(artifactBytes, headerSha, headerSize);
    }

    private static void ValidateArtifactMetadata(
        byte[] bytes,
        string? artifactShaHeader,
        long? artifactSizeHeader,
        string? expectedSha,
        long? expectedSize,
        Guid sessionId)
    {
        if (expectedSize.HasValue && expectedSize.Value != bytes.LongLength)
        {
            throw new InvalidOperationException(
                $"FL artifact size mismatch for session {sessionId}. Expected {expectedSize.Value}, got {bytes.LongLength}.");
        }
        if (artifactSizeHeader.HasValue && artifactSizeHeader.Value != bytes.LongLength)
        {
            throw new InvalidOperationException(
                $"FL artifact header size mismatch for session {sessionId}. Header {artifactSizeHeader.Value}, bytes {bytes.LongLength}.");
        }

        var computedSha = ComputeSha256Hex(bytes);
        var normalizedHeaderSha = NormalizeSha256(artifactShaHeader);
        if (normalizedHeaderSha is not null && !string.Equals(computedSha, normalizedHeaderSha, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"FL artifact SHA mismatch for session {sessionId}. Header {normalizedHeaderSha}, computed {computedSha}.");
        }
        if (expectedSha is not null && !string.Equals(computedSha, expectedSha, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"FL artifact expected SHA mismatch for session {sessionId}. Expected {expectedSha}, computed {computedSha}.");
        }
    }

    private static string ComputeSha256Hex(byte[] bytes)
    {
        var hash = SHA256.HashData(bytes);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static async Task<string> ComputeSha256HexAsync(Stream stream, CancellationToken cancellationToken)
    {
        if (stream.CanSeek)
            stream.Position = 0;
        var hash = await SHA256.HashDataAsync(stream, cancellationToken);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static string? NormalizeSha256(string? sha)
    {
        if (string.IsNullOrWhiteSpace(sha))
            return null;
        var normalized = sha.Trim().ToLowerInvariant();
        return normalized.Length == 64 ? normalized : null;
    }

    private static bool IsExternalPlaceholderModelPath(string? outputModelPath) =>
        !string.IsNullOrWhiteSpace(outputModelPath) &&
        outputModelPath.StartsWith("fl-models/", StringComparison.OrdinalIgnoreCase);

    private static string BuildOnnxInputSpecJson(int outputImageSize)
    {
        var size = Math.Max(1, outputImageSize);
        return JsonSerializer.Serialize(new[]
        {
            new
            {
                name = "input",
                shape = new[] { 1, 3, size, size },
                dtype = "float32"
            }
        });
    }

    private static string BuildOnnxOutputSpecJson(int outputNumClasses)
    {
        var classes = Math.Max(2, outputNumClasses);
        return JsonSerializer.Serialize(new[]
        {
            new
            {
                name = "logits",
                shape = new[] { 1, classes },
                dtype = "float32"
            }
        });
    }

    private async Task<string?> ResolveDefaultModalityForTaskAsync(string task, CancellationToken cancellationToken)
    {
        return await Db.AIModels
            .AsNoTracking()
            .Where(m => m.Task == task && !string.IsNullOrWhiteSpace(m.TargetModality))
            .OrderByDescending(m => m.IsActive)
            .ThenByDescending(m => m.CreatedAt)
            .Select(m => m.TargetModality)
            .FirstOrDefaultAsync(cancellationToken);
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];

    private sealed record ExternalArtifactPayload(
        byte[] Bytes,
        string? Sha256,
        long? SizeBytes);
}
