using System.Text;
using Midss.Core.Entities;
using Midss.Infrastructure.Orthanc;
using Midss.Tests.TestSupport;

namespace Midss.Tests.Orthanc;

public sealed class OrthancClientFactoryTests
{
    [Fact]
    public async Task CreateClientAsync_ConfiguresInstitutionUrlAndBasicAuth()
    {
        var http = new RecordingHttpClientFactory { ResponseBody = """["s1","s2"]""" };
        using var db = TestDb.Create(new FakeTenantContext());
        var institution = Institution("http://orthanc-a:8042", "user", "secret");
        db.Institutions.Add(institution);
        await db.SaveChangesAsync();
        var factory = new OrthancClientFactory(db, http, new FakeTenantContext());

        var client = await factory.CreateClientAsync(institution.Id);
        var ids = await client.GetStudyIdsAsync(CancellationToken.None);

        Assert.Equal(["s1", "s2"], ids);
        var request = Assert.Single(http.Requests);
        Assert.Equal("orthanc-a", request.RequestUri!.Host);
        Assert.Equal(8042, request.RequestUri.Port);
        var authorization = request.Headers.Authorization ?? throw new Xunit.Sdk.XunitException("no Authorization header");
        Assert.Equal("Basic", authorization.Scheme);
        Assert.Equal("user:secret", Encoding.ASCII.GetString(Convert.FromBase64String(authorization.Parameter!)));
    }

    [Fact]
    public async Task CreateClientAsync_WithoutCredentials_SendsNoAuthorization()
    {
        var http = new RecordingHttpClientFactory();
        using var db = TestDb.Create(new FakeTenantContext());
        var institution = Institution("http://orthanc-b:8043", null, null);
        db.Institutions.Add(institution);
        await db.SaveChangesAsync();
        var factory = new OrthancClientFactory(db, http, new FakeTenantContext());

        var client = await factory.CreateClientAsync(institution.Id);
        await client.GetStudyIdsAsync(CancellationToken.None);

        Assert.Null(Assert.Single(http.Requests).Headers.Authorization);
    }

    [Fact]
    public async Task CreateClientAsync_UnknownInstitution_Throws()
    {
        using var db = TestDb.Create(new FakeTenantContext());
        var factory = new OrthancClientFactory(db, new RecordingHttpClientFactory(), new FakeTenantContext());

        await Assert.ThrowsAsync<InvalidOperationException>(() => factory.CreateClientAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task CreateClientForCurrentTenantAsync_UsesTenantStrategy()
    {
        var http = new RecordingHttpClientFactory();
        using var db = TestDb.Create(new FakeTenantContext());
        var institution = Institution("http://orthanc-c:8044", null, null);
        db.Institutions.Add(institution);
        await db.SaveChangesAsync();
        var factory = new OrthancClientFactory(db, http, new FakeTenantContext(institution.Id));

        var client = await factory.CreateClientForCurrentTenantAsync();
        await client.GetStudyIdsAsync(CancellationToken.None);

        Assert.Equal("orthanc-c", Assert.Single(http.Requests).RequestUri!.Host);
    }

    [Fact]
    public async Task CreateClientForCurrentTenantAsync_NoTenant_Throws()
    {
        using var db = TestDb.Create(new FakeTenantContext());
        var factory = new OrthancClientFactory(db, new RecordingHttpClientFactory(), new FakeTenantContext());

        await Assert.ThrowsAsync<InvalidOperationException>(() => factory.CreateClientForCurrentTenantAsync());
    }

    private static Institution Institution(string url, string? user, string? password) => new()
    {
        Name = "Test institution",
        Slug = Guid.NewGuid().ToString("N")[..8],
        OrthancBaseUrl = url,
        OrthancUsername = user,
        OrthancPassword = password
    };
}
