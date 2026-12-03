using Microsoft.EntityFrameworkCore;
using Midss.Core.Services;
using Midss.Infrastructure.Data;

namespace Midss.Tests.TestSupport;

/// <summary>
/// Creates an <see cref="AppDbContext"/> on the EF Core in-memory provider. Contexts created
/// with the same <paramref name="databaseName"/> share data, so a test can seed with one
/// tenant and query with another.
/// </summary>
internal static class TestDb
{
    public static AppDbContext Create(ITenantContext tenant, string? databaseName = null)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(databaseName ?? Guid.NewGuid().ToString())
            .Options;

        return new AppDbContext(options, tenant);
    }
}
