using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Midss.Core.Entities;
using Midss.Infrastructure.Orthanc;
using Midss.Infrastructure.Services;
using Midss.Tests.TestSupport;

namespace Midss.Tests.Studies;

public sealed class StudyCacheServiceTests
{
    [Fact]
    public async Task SyncAllFromOrthancAsync_SuperAdmin_UnreachableOrthanc_LogsWarningAndContinues()
    {
        var tenant = new FakeTenantContext(isSuperAdmin: true);
        using var db = TestDb.Create(tenant);
        db.Institutions.Add(new Institution
        {
            Name = "Offline clinic",
            Slug = "offline",
            OrthancBaseUrl = "http://orthanc-offline:8042"
        });
        await db.SaveChangesAsync();

        var http = new RecordingHttpClientFactory { Unreachable = true };
        var logger = new ListLogger<StudyCacheService>();
        var scopes = new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
        var service = new StudyCacheService(db, new OrthancClientFactory(db, http, tenant), scopes, tenant, logger);

        var synced = await service.SyncAllFromOrthancAsync(CancellationToken.None);

        Assert.Equal(0, synced);
        var warning = Assert.Single(logger.Entries, e => e.Level == LogLevel.Warning);
        Assert.Contains("Offline clinic", warning.Message);
        Assert.IsType<HttpRequestException>(warning.Exception);
    }
}
