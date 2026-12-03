using Microsoft.Extensions.Caching.Memory;

namespace Midss.Infrastructure.Storage;

/// <summary>
/// Process-wide, size-bounded cache of model artifacts (the raw ONNX bytes), keyed by
/// storage file name. Registered as a singleton and used by <see cref="CachingModelStorageProxy"/>.
/// It owns its own <see cref="MemoryCache"/> so the size limit does not affect the shared
/// application cache.
/// </summary>
public sealed class ModelArtifactCache : IDisposable
{
    // A retinopathy ONNX model is ~43 MB, so this keeps a handful of models in memory.
    private const long SizeLimitBytes = 256L * 1024 * 1024;
    private static readonly TimeSpan SlidingExpiration = TimeSpan.FromMinutes(30);

    private readonly MemoryCache _cache = new(new MemoryCacheOptions { SizeLimit = SizeLimitBytes });

    public bool TryGet(string fileName, out byte[] bytes)
    {
        if (_cache.TryGetValue(fileName, out byte[]? cached) && cached is not null)
        {
            bytes = cached;
            return true;
        }

        bytes = [];
        return false;
    }

    public void Set(string fileName, byte[] bytes) =>
        _cache.Set(fileName, bytes, new MemoryCacheEntryOptions
        {
            Size = bytes.LongLength,
            SlidingExpiration = SlidingExpiration
        });

    public void Remove(string fileName) => _cache.Remove(fileName);

    public void Dispose() => _cache.Dispose();
}
