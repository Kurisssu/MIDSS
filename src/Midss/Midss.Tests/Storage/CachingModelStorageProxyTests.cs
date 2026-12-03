using Microsoft.Extensions.Logging.Abstractions;
using Midss.Core.Services;
using Midss.Infrastructure.Storage;

namespace Midss.Tests.Storage;

public sealed class CachingModelStorageProxyTests
{
    [Fact]
    public async Task DownloadModelAsync_SecondCall_IsServedFromCache()
    {
        var storage = new CountingStorage { ["model.onnx"] = [1, 2, 3] };
        using var cache = new ModelArtifactCache();
        var proxy = new CachingModelStorageProxy(storage, cache, NullLogger<CachingModelStorageProxy>.Instance);

        var first = await ReadAllAsync(await proxy.DownloadModelAsync("model.onnx"));
        var second = await ReadAllAsync(await proxy.DownloadModelAsync("model.onnx"));

        Assert.Equal([1, 2, 3], first);
        Assert.Equal(first, second);
        Assert.Equal(1, storage.Downloads);
    }

    [Fact]
    public async Task UploadModelAsync_InvalidatesCachedCopy()
    {
        var storage = new CountingStorage { ["model.onnx"] = [1] };
        using var cache = new ModelArtifactCache();
        var proxy = new CachingModelStorageProxy(storage, cache, NullLogger<CachingModelStorageProxy>.Instance);
        await proxy.DownloadModelAsync("model.onnx");

        await proxy.UploadModelAsync("model.onnx", new MemoryStream([9, 9]));
        var afterUpload = await ReadAllAsync(await proxy.DownloadModelAsync("model.onnx"));

        Assert.Equal([9, 9], afterUpload);
        Assert.Equal(2, storage.Downloads);
    }

    [Fact]
    public async Task DeleteModelAsync_InvalidatesCachedCopy()
    {
        var storage = new CountingStorage { ["model.onnx"] = [1] };
        using var cache = new ModelArtifactCache();
        var proxy = new CachingModelStorageProxy(storage, cache, NullLogger<CachingModelStorageProxy>.Instance);
        await proxy.DownloadModelAsync("model.onnx");

        await proxy.DeleteModelAsync("model.onnx");

        Assert.False(cache.TryGet("model.onnx", out _));
        Assert.False(await proxy.ModelExistsAsync("model.onnx"));
    }

    private static async Task<byte[]> ReadAllAsync(Stream stream)
    {
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer);
        return buffer.ToArray();
    }

    /// <summary>In-memory real subject that counts how often it is asked for a download.</summary>
    private sealed class CountingStorage : Dictionary<string, byte[]>, IModelStorageService
    {
        public int Downloads { get; private set; }

        public Task<Stream> DownloadModelAsync(string fileName, CancellationToken cancellationToken = default)
        {
            Downloads++;
            return Task.FromResult<Stream>(new MemoryStream(this[fileName]));
        }

        public async Task<string> UploadModelAsync(string fileName, Stream fileStream, string contentType = "application/octet-stream", CancellationToken cancellationToken = default)
        {
            using var buffer = new MemoryStream();
            await fileStream.CopyToAsync(buffer, cancellationToken);
            this[fileName] = buffer.ToArray();
            return $"memory://{fileName}";
        }

        public Task DeleteModelAsync(string fileName, CancellationToken cancellationToken = default)
        {
            Remove(fileName);
            return Task.CompletedTask;
        }

        public Task<bool> ModelExistsAsync(string fileName, CancellationToken cancellationToken = default) =>
            Task.FromResult(ContainsKey(fileName));

        public Task<string> GetModelDownloadUrlAsync(string fileName, int expirySeconds = 3600) =>
            Task.FromResult($"memory://{fileName}");

        public Task<List<string>> ListModelsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Keys.ToList());
    }
}
