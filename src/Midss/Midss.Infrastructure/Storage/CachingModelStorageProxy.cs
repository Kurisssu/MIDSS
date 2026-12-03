using Microsoft.Extensions.Logging;
using Midss.Core.Services;

namespace Midss.Infrastructure.Storage;

/// <summary>
/// Caching proxy (GoF Proxy) in front of the real model storage. It implements the same
/// <see cref="IModelStorageService"/> interface as the object it stands for, so callers do not
/// know it exists, and it controls access to that object: model downloads are served from
/// <see cref="ModelArtifactCache"/> after the first one, instead of fetching the ~43 MB ONNX
/// file from MinIO for every analysis job. Uploads and deletes go through to the real
/// storage and invalidate the cached copy.
/// </summary>
public sealed class CachingModelStorageProxy : IModelStorageService
{
    private readonly IModelStorageService _storage;
    private readonly ModelArtifactCache _cache;
    private readonly ILogger<CachingModelStorageProxy> _logger;

    public CachingModelStorageProxy(
        IModelStorageService storage,
        ModelArtifactCache cache,
        ILogger<CachingModelStorageProxy> logger)
    {
        _storage = storage;
        _cache = cache;
        _logger = logger;
    }

    public async Task<Stream> DownloadModelAsync(string fileName, CancellationToken cancellationToken = default)
    {
        if (_cache.TryGet(fileName, out var cached))
        {
            _logger.LogInformation("Model {FileName} served from the in-memory cache", fileName);
            return new MemoryStream(cached, writable: false);
        }

        await using var source = await _storage.DownloadModelAsync(fileName, cancellationToken);
        using var buffer = new MemoryStream();
        await source.CopyToAsync(buffer, cancellationToken);
        var bytes = buffer.ToArray();

        _cache.Set(fileName, bytes);
        return new MemoryStream(bytes, writable: false);
    }

    public async Task<string> UploadModelAsync(
        string fileName,
        Stream fileStream,
        string contentType = "application/octet-stream",
        CancellationToken cancellationToken = default)
    {
        var url = await _storage.UploadModelAsync(fileName, fileStream, contentType, cancellationToken);
        _cache.Remove(fileName);
        return url;
    }

    public async Task DeleteModelAsync(string fileName, CancellationToken cancellationToken = default)
    {
        await _storage.DeleteModelAsync(fileName, cancellationToken);
        _cache.Remove(fileName);
    }

    public Task<bool> ModelExistsAsync(string fileName, CancellationToken cancellationToken = default) =>
        _storage.ModelExistsAsync(fileName, cancellationToken);

    public Task<string> GetModelDownloadUrlAsync(string fileName, int expirySeconds = 3600) =>
        _storage.GetModelDownloadUrlAsync(fileName, expirySeconds);

    public Task<List<string>> ListModelsAsync(CancellationToken cancellationToken = default) =>
        _storage.ListModelsAsync(cancellationToken);
}
