using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Midss.Api.Controllers;
using Midss.Core.Contracts.Dashboard;
using Midss.Core.Entities;
using Midss.Infrastructure.Identity;
using Midss.Tests.TestSupport;

namespace Midss.Tests.Dashboard;

public sealed class DashboardControllerTests
{
    private static readonly Guid InstitutionA = Guid.NewGuid();
    private static readonly Guid InstitutionB = Guid.NewGuid();

    [Fact]
    public async Task Get_InstitutionAdmin_SeesOnlyOwnFigures()
    {
        var databaseName = await SeedAsync();
        using var db = TestDb.Create(new FakeTenantContext(InstitutionA), databaseName);
        var controller = Controller(db, new FakeTenantContext(InstitutionA), "Admin");

        var dashboard = Value(await controller.Get(CancellationToken.None));

        Assert.Equal(2, dashboard.StudiesThisMonth);       // A: 2 this month, 1 last month; B is invisible
        Assert.Equal(100, dashboard.StudiesTrendPct);
        Assert.Equal(2, dashboard.AiAnalysesThisMonth);
        Assert.Equal(1, dashboard.InProgress);
        Assert.Equal(1, dashboard.ActiveUsers);            // the inactive A user and the B user are not counted
        Assert.Equal(3, dashboard.RecentStudies.Count);
        Assert.All(dashboard.RecentStudies, s => Assert.StartsWith("a-", s.OrthancStudyId));

        var analysis = Assert.Single(dashboard.RecentAnalyses);
        Assert.Equal("ResNet-18", analysis.ModelName);
        Assert.Equal("Moderate DR", analysis.PredictedClassName);
        Assert.Equal("moderate", analysis.Severity);
        Assert.Equal("Pop^Ion", analysis.StudyLabel);
    }

    [Fact]
    public async Task Get_Doctor_DoesNotSeeUserCount()
    {
        var databaseName = await SeedAsync();
        using var db = TestDb.Create(new FakeTenantContext(InstitutionA), databaseName);
        var controller = Controller(db, new FakeTenantContext(InstitutionA), "Doctor");

        Assert.Null(Value(await controller.Get(CancellationToken.None)).ActiveUsers);
    }

    [Theory]
    [InlineData(10, 0, 0)]
    [InlineData(15, 10, 50)]
    [InlineData(5, 10, -50)]
    public void TrendPct_ComparesWithPreviousMonth(int current, int previous, int expected)
    {
        Assert.Equal(expected, DashboardController.TrendPct(current, previous));
    }

    private static DashboardController Controller(Midss.Infrastructure.Data.AppDbContext db, FakeTenantContext tenant, string role)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, role)], "test"));
        return new DashboardController(db, tenant)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = user } }
        };
    }

    private static DashboardDto Value(ActionResult<DashboardDto> result) =>
        Assert.IsType<DashboardDto>(Assert.IsType<OkObjectResult>(result.Result).Value);

    private static async Task<string> SeedAsync()
    {
        var databaseName = Guid.NewGuid().ToString();
        using var db = TestDb.Create(new FakeTenantContext(), databaseName);
        var now = DateTime.UtcNow;
        var lastMonth = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddDays(-3);

        var patientA = new Patient { Id = Guid.NewGuid(), PatientId = "P-1", PatientName = "Pop^Ion", InstitutionId = InstitutionA };
        var studyA1 = new ImagingStudy { Id = Guid.NewGuid(), OrthancStudyId = "a-1", InstitutionId = InstitutionA, PatientDbId = patientA.Id, CreatedAtUtc = now, ModalitiesInStudy = ["OP"] };
        var studyA2 = new ImagingStudy { Id = Guid.NewGuid(), OrthancStudyId = "a-2", InstitutionId = InstitutionA, CreatedAtUtc = now.AddMinutes(-5) };
        var studyA3 = new ImagingStudy { Id = Guid.NewGuid(), OrthancStudyId = "a-3", InstitutionId = InstitutionA, CreatedAtUtc = lastMonth };
        var studyB = new ImagingStudy { Id = Guid.NewGuid(), OrthancStudyId = "b-1", InstitutionId = InstitutionB, CreatedAtUtc = now };
        var model = new AIModel
        {
            Id = Guid.NewGuid(), Name = "ResNet-18", Task = "retinopathy", Version = "v1", StorageFileName = "m.onnx",
            ClassNames = """["No DR","Mild","Moderate DR","Severe","Proliferative"]""",
            ClassSeverities = """["none","mild","moderate","severe","proliferative"]"""
        };
        db.Patients.Add(patientA);
        db.ImagingStudies.AddRange(studyA1, studyA2, studyA3, studyB);
        db.AIModels.Add(model);
        db.AIAnalysisJobs.AddRange(
            new AIAnalysisJob { Id = Guid.NewGuid(), StudyId = studyA1.Id, ModelId = model.Id, Status = AnalysisJobStatus.Completed, PredictionClass = 2, Confidence = 0.98m, CreatedAtUtc = now, FinishedAtUtc = now },
            new AIAnalysisJob { Id = Guid.NewGuid(), StudyId = studyA2.Id, ModelId = model.Id, Status = AnalysisJobStatus.Running, CreatedAtUtc = now },
            new AIAnalysisJob { Id = Guid.NewGuid(), StudyId = studyB.Id, ModelId = model.Id, Status = AnalysisJobStatus.Queued, CreatedAtUtc = now });
        db.Users.AddRange(
            new ApplicationUser { Id = Guid.NewGuid(), UserName = "a1", InstitutionId = InstitutionA, IsActive = true },
            new ApplicationUser { Id = Guid.NewGuid(), UserName = "a2", InstitutionId = InstitutionA, IsActive = false },
            new ApplicationUser { Id = Guid.NewGuid(), UserName = "b1", InstitutionId = InstitutionB, IsActive = true });
        await db.SaveChangesAsync();
        return databaseName;
    }
}
