using Midss.Core.Services;

namespace Midss.Tests.TestSupport;

/// <summary>In-memory <see cref="IModelStorageService"/>: file name → bytes.</summary>
internal sealed class InMemoryModelStorage : Dictionary<string, byte[]>, IModelStorageService
{
    public List<string> Uploads { get; } = [];

    public async Task<string> UploadModelAsync(string fileName, Stream fileStream, string contentType = "application/octet-stream", CancellationToken cancellationToken = default)
    {
        using var buffer = new MemoryStream();
        await fileStream.CopyToAsync(buffer, cancellationToken);
        this[fileName] = buffer.ToArray();
        Uploads.Add(fileName);
        return $"minio://test/{fileName}";
    }

    public Task<Stream> DownloadModelAsync(string fileName, CancellationToken cancellationToken = default) =>
        Task.FromResult<Stream>(new MemoryStream(this[fileName]));

    public Task<bool> ModelExistsAsync(string fileName, CancellationToken cancellationToken = default) =>
        Task.FromResult(ContainsKey(fileName));

    public Task DeleteModelAsync(string fileName, CancellationToken cancellationToken = default)
    {
        Remove(fileName);
        return Task.CompletedTask;
    }

    public Task<string> GetModelDownloadUrlAsync(string fileName, int expirySeconds = 3600) =>
        Task.FromResult($"minio://test/{fileName}");

    public Task<List<string>> ListModelsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Keys.ToList());
}
