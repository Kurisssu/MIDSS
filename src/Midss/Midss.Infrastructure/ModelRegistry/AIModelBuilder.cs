using Midss.Core.Entities;

namespace Midss.Infrastructure.ModelRegistry;

/// <summary>
/// Builder (GoF) for <see cref="AIModel"/>, the registry entity with ~30 optional properties.
/// Each step sets one coherent group of fields; <see cref="Build"/> checks the one invariant
/// both registration flows rely on (the artifact location) and stamps the creation time.
/// A builder instance produces a single model.
/// </summary>
public sealed class AIModelBuilder
{
    private readonly AIModel _model = new() { Id = Guid.NewGuid() };

    public AIModelBuilder ForTask(string task, string version)
    {
        _model.Task = task;
        _model.Version = version;
        return this;
    }

    public AIModelBuilder Named(string name, string? description)
    {
        _model.Name = name;
        _model.Description = description;
        return this;
    }

    public AIModelBuilder WithArtifact(string storageFileName)
    {
        _model.StorageFileName = storageFileName;
        return this;
    }

    public AIModelBuilder WithAccuracy(decimal? accuracy)
    {
        _model.Accuracy = accuracy;
        return this;
    }

    public AIModelBuilder Active(bool isActive)
    {
        _model.IsActive = isActive;
        return this;
    }

    public AIModelBuilder WithTrainingSource(string? trainingSource)
    {
        _model.TrainingSource = trainingSource;
        return this;
    }

    public AIModelBuilder WithShape(int? numClasses, string? inputShape)
    {
        _model.NumClasses = numClasses;
        _model.InputShape = inputShape;
        return this;
    }

    public AIModelBuilder WithOutputClasses(int? numOutputClasses)
    {
        _model.NumOutputClasses = numOutputClasses;
        return this;
    }

    public AIModelBuilder ForModality(string? targetModality)
    {
        _model.TargetModality = targetModality;
        return this;
    }

    public AIModelBuilder WithClinicalMetadata(string? supportedRegions, string? detectablePathologies)
    {
        _model.SupportedRegions = supportedRegions;
        _model.DetectablePathologies = detectablePathologies;
        return this;
    }

    public AIModelBuilder WithClasses(string? names, string? severities, string? recommendations)
    {
        _model.ClassNames = names;
        _model.ClassSeverities = severities;
        _model.ClassRecommendations = recommendations;
        return this;
    }

    public AIModelBuilder WithPreprocessing(string? method, int? imageSize, string? mean, string? std)
    {
        _model.PreprocessingMethod = method;
        _model.PreprocessingImageSize = imageSize;
        _model.PreprocessingMean = mean;
        _model.PreprocessingStd = std;
        return this;
    }

    public AIModelBuilder WithOnnxSpecs(string? inputSpec, string? outputSpec)
    {
        _model.OnnxInputSpec = inputSpec;
        _model.OnnxOutputSpec = outputSpec;
        return this;
    }

    public AIModel Build()
    {
        if (string.IsNullOrWhiteSpace(_model.StorageFileName))
            throw new InvalidOperationException("An AI model needs a stored artifact before it can be registered.");

        _model.CreatedAt = DateTime.UtcNow;
        return _model;
    }
}
