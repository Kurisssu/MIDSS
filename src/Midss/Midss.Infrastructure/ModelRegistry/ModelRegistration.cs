using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Midss.Core.Entities;
using Midss.Core.Services;
using Midss.Infrastructure.Data;

namespace Midss.Infrastructure.ModelRegistry;

/// <summary>
/// Template Method (GoF) for putting a model in the registry. <see cref="RegisterAsync"/> fixes
/// the order of the steps — look up task + version, store the artifact, then either update the
/// existing entry or create a new one — while each source (a manual upload, a finished FL
/// session) supplies the steps that differ. Creating the entity is a Factory Method
/// (<see cref="CreateModelAsync"/>) that receives a pre-filled <see cref="AIModelBuilder"/>.
/// </summary>
public abstract class ModelRegistration
{
    protected ModelRegistration(AppDbContext db, IModelStorageService storage, ILogger logger)
    {
        Db = db;
        Storage = storage;
        Logger = logger;
    }

    protected AppDbContext Db { get; }

    protected IModelStorageService Storage { get; }

    protected ILogger Logger { get; }

    /// <summary>Registry key, part 1: what the model does.</summary>
    protected abstract string ModelTask { get; }

    /// <summary>Registry key, part 2: which release of the model this is.</summary>
    protected abstract string ModelVersion { get; }

    /// <summary>The template method. Subclasses customise the steps, not their order.</summary>
    public async Task<AIModel> RegisterAsync(CancellationToken cancellationToken)
    {
        var existing = await Db.AIModels
            .FirstOrDefaultAsync(m => m.Task == ModelTask && m.Version == ModelVersion, cancellationToken);
        if (existing is not null && !UpdatesExistingModel)
            throw new DuplicateModelException(ModelTask, ModelVersion);

        var storageFileName = await StoreArtifactAsync(cancellationToken);

        if (existing is not null)
        {
            await UpdateExistingAsync(existing, storageFileName, cancellationToken);
            return existing;
        }

        var builder = new AIModelBuilder()
            .ForTask(ModelTask, ModelVersion)
            .WithArtifact(storageFileName);
        var model = await CreateModelAsync(builder, cancellationToken);

        Db.AIModels.Add(model);
        await SaveAsync(cancellationToken);
        OnRegistered(model);
        return model;
    }

    /// <summary>Hook: whether an entry with the same task and version may be updated instead of rejected.</summary>
    protected virtual bool UpdatesExistingModel => false;

    /// <summary>Primitive step: put the artifact in storage and return its storage file name.</summary>
    protected abstract Task<string> StoreArtifactAsync(CancellationToken cancellationToken);

    /// <summary>Hook: refresh an existing entry. Only called when <see cref="UpdatesExistingModel"/> is true.</summary>
    protected virtual Task UpdateExistingAsync(AIModel existing, string storageFileName, CancellationToken cancellationToken) =>
        throw new NotSupportedException($"{GetType().Name} does not update existing models.");

    /// <summary>Factory method: finish the pre-filled builder (task, version, artifact) and build the entity.</summary>
    protected abstract Task<AIModel> CreateModelAsync(AIModelBuilder builder, CancellationToken cancellationToken);

    /// <summary>Hook: persist the new entry. Overridden when the caller owns the unit of work.</summary>
    protected virtual Task SaveAsync(CancellationToken cancellationToken) => Db.SaveChangesAsync(cancellationToken);

    /// <summary>Hook: runs after a new entry was added.</summary>
    protected virtual void OnRegistered(AIModel model)
    {
    }
}
