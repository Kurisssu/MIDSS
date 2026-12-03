using Microsoft.Extensions.Logging;
using Midss.Core.Entities;
using Midss.Core.Services;
using Midss.Infrastructure.Data;

namespace Midss.Infrastructure.ModelRegistry;

/// <summary>Metadata and file of an ONNX model uploaded by an administrator.</summary>
public sealed record UploadedModelInput(
    Stream Content,
    string OriginalFileName,
    long SizeBytes,
    string Name,
    string? Description,
    string Task,
    string Version,
    decimal? Accuracy,
    bool IsActive,
    int? NumClasses,
    string? InputShape,
    string? TrainingSource,
    string? TargetModality,
    string? SupportedRegions,
    string? DetectablePathologies,
    string? ClassNames,
    string? ClassSeverities,
    string? ClassRecommendations,
    string? PreprocessingMethod,
    string? PreprocessingMean,
    string? PreprocessingStd,
    int? PreprocessingImageSize,
    string? OnnxInputSpec,
    string? OnnxOutputSpec);

/// <summary>
/// Registration of a manually uploaded model: a duplicate task + version is rejected, the file
/// gets a unique storage name, and the entry is saved immediately.
/// </summary>
public sealed class UploadedModelRegistration : ModelRegistration
{
    private readonly UploadedModelInput _input;

    public UploadedModelRegistration(
        AppDbContext db,
        IModelStorageService storage,
        ILogger logger,
        UploadedModelInput input)
        : base(db, storage, logger)
    {
        _input = input;
    }

    protected override string ModelTask => _input.Task;

    protected override string ModelVersion => _input.Version;

    protected override async Task<string> StoreArtifactAsync(CancellationToken cancellationToken)
    {
        var fileExtension = Path.GetExtension(_input.OriginalFileName);
        var sanitizedName = string.Join("_", _input.Name.Split(Path.GetInvalidFileNameChars()));
        var fileName = $"{sanitizedName}_v{_input.Version}_{Guid.NewGuid():N}{fileExtension}";

        Logger.LogInformation("Uploading model file {FileName} ({Size} bytes)", fileName, _input.SizeBytes);
        await Storage.UploadModelAsync(fileName, _input.Content, "application/octet-stream", cancellationToken);
        return fileName;
    }

    protected override Task<AIModel> CreateModelAsync(AIModelBuilder builder, CancellationToken cancellationToken)
    {
        var model = builder
            .Named(_input.Name, _input.Description)
            .WithAccuracy(_input.Accuracy)
            .Active(_input.IsActive)
            .WithShape(_input.NumClasses, _input.InputShape)
            .WithTrainingSource(_input.TrainingSource)
            .ForModality(_input.TargetModality)
            .WithClinicalMetadata(_input.SupportedRegions, _input.DetectablePathologies)
            .WithClasses(_input.ClassNames, _input.ClassSeverities, _input.ClassRecommendations)
            .WithPreprocessing(_input.PreprocessingMethod, _input.PreprocessingImageSize, _input.PreprocessingMean, _input.PreprocessingStd)
            .WithOnnxSpecs(_input.OnnxInputSpec, _input.OnnxOutputSpec)
            .Build();

        return Task.FromResult(model);
    }

    protected override void OnRegistered(AIModel model) =>
        Logger.LogInformation(
            "AI model uploaded successfully: {ModelName} v{Version} (Task: {Task})",
            model.Name, model.Version, model.Task);
}
