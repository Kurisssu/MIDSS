using Microsoft.EntityFrameworkCore;
using Midss.Core.Entities;
using Midss.Infrastructure.Services;
using Midss.Tests.TestSupport;

namespace Midss.Tests.Tenancy;

/// <summary>
/// The tenant strategy (<c>ITenantContext</c>) decides which rows the global query filters let through.
/// </summary>
public sealed class TenantQueryFilterTests
{
    private static readonly Guid InstitutionA = Guid.NewGuid();
    private static readonly Guid InstitutionB = Guid.NewGuid();

    [Fact]
    public async Task InstitutionTenant_SeesOnlyItsOwnStudiesAndPatients()
    {
        var databaseName = await SeedAsync();
        using var db = TestDb.Create(new FakeTenantContext(InstitutionA), databaseName);

        Assert.Equal(["study-a"], await db.ImagingStudies.Select(s => s.OrthancStudyId).ToListAsync());
        Assert.Equal(["patient-a"], await db.Patients.Select(p => p.PatientId).ToListAsync());
    }

    [Fact]
    public async Task NullTenant_SeesEverything()
    {
        var databaseName = await SeedAsync();
        using var db = TestDb.Create(NullTenantContext.Instance, databaseName);

        Assert.Equal(2, await db.ImagingStudies.CountAsync());
        Assert.Equal(2, await db.Patients.CountAsync());
    }

    private static async Task<string> SeedAsync()
    {
        var databaseName = Guid.NewGuid().ToString();
        using var db = TestDb.Create(NullTenantContext.Instance, databaseName);
        db.Patients.AddRange(
            new Patient { Id = Guid.NewGuid(), PatientId = "patient-a", InstitutionId = InstitutionA },
            new Patient { Id = Guid.NewGuid(), PatientId = "patient-b", InstitutionId = InstitutionB });
        db.ImagingStudies.AddRange(
            new ImagingStudy { Id = Guid.NewGuid(), OrthancStudyId = "study-a", InstitutionId = InstitutionA },
            new ImagingStudy { Id = Guid.NewGuid(), OrthancStudyId = "study-b", InstitutionId = InstitutionB });
        await db.SaveChangesAsync();
        return databaseName;
    }
}
