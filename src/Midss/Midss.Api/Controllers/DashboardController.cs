using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Midss.Api.Security;
using Midss.Core.Contracts.Dashboard;
using Midss.Core.Entities;
using Midss.Core.Services;
using Midss.Infrastructure.Data;

namespace Midss.Api.Controllers;

/// <summary>
/// Home-page figures. Studies are scoped by the tenant query filter; analyses have no filter of
/// their own, so they are restricted to jobs whose study is visible to the caller.
/// </summary>
[ApiController]
[Route("api/dashboard")]
[Authorize(Roles = MidssRoles.AnyStaff)]
public sealed class DashboardController : ControllerBase
{
    private const int RecentItems = 4;

    private readonly AppDbContext _db;
    private readonly ITenantContext _tenantContext;

    public DashboardController(AppDbContext db, ITenantContext tenantContext)
    {
        _db = db;
        _tenantContext = tenantContext;
    }

    [HttpGet]
    public async Task<ActionResult<DashboardDto>> Get(CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var previousMonthStart = monthStart.AddMonths(-1);

        var studies = _db.ImagingStudies.AsNoTracking();
        var jobs = _db.AIAnalysisJobs.AsNoTracking()
            .Where(j => _db.ImagingStudies.Any(s => s.Id == j.StudyId));

        var studiesThisMonth = await studies.CountAsync(s => s.CreatedAtUtc >= monthStart, cancellationToken);
        var studiesLastMonth = await studies.CountAsync(
            s => s.CreatedAtUtc >= previousMonthStart && s.CreatedAtUtc < monthStart, cancellationToken);
        var analysesThisMonth = await jobs.CountAsync(j => j.CreatedAtUtc >= monthStart, cancellationToken);
        var analysesLastMonth = await jobs.CountAsync(
            j => j.CreatedAtUtc >= previousMonthStart && j.CreatedAtUtc < monthStart, cancellationToken);
        var inProgress = await jobs.CountAsync(
            j => j.Status == AnalysisJobStatus.Queued || j.Status == AnalysisJobStatus.Running, cancellationToken);

        int? activeUsers = null;
        if (User.IsInRole(MidssRoles.SuperAdmin) || User.IsInRole(MidssRoles.Admin))
        {
            var users = _db.Users.AsNoTracking().Where(u => u.IsActive);
            if (_tenantContext.InstitutionId is Guid institutionId)
                users = users.Where(u => u.InstitutionId == institutionId);
            activeUsers = await users.CountAsync(cancellationToken);
        }

        var recentStudies = await studies
            .OrderByDescending(s => s.CreatedAtUtc)
            .Take(RecentItems)
            .Select(s => new RecentStudyDto(
                s.OrthancStudyId,
                s.Patient != null ? s.Patient.PatientName : null,
                s.Patient != null ? s.Patient.PatientId : null,
                s.ModalitiesInStudy,
                s.CreatedAtUtc,
                s.Series.Count))
            .ToListAsync(cancellationToken);

        var recentJobs = await jobs
            .Where(j => j.Status == AnalysisJobStatus.Completed)
            .OrderByDescending(j => j.FinishedAtUtc)
            .Take(RecentItems)
            .Select(j => new
            {
                j.Id,
                j.StudyId,
                j.PredictionClass,
                j.Confidence,
                FinishedAtUtc = j.FinishedAtUtc ?? j.CreatedAtUtc,
                ModelName = j.Model.Name,
                j.Model.ClassNames,
                j.Model.ClassSeverities
            })
            .ToListAsync(cancellationToken);

        var studyIds = recentJobs.Select(j => j.StudyId).Distinct().ToList();
        var studyLabels = await studies
            .Where(s => studyIds.Contains(s.Id))
            .Select(s => new
            {
                s.Id,
                Label = s.Patient != null ? (s.Patient.PatientName ?? s.Patient.PatientId) : null,
                s.OrthancStudyId
            })
            .ToDictionaryAsync(s => s.Id, s => s.Label ?? s.OrthancStudyId, cancellationToken);

        var recentAnalyses = recentJobs
            .Select(j => new RecentAnalysisDto(
                j.Id,
                j.ModelName,
                studyLabels.GetValueOrDefault(j.StudyId, "—"),
                j.PredictionClass,
                JsonArrayItem(j.ClassNames, j.PredictionClass),
                JsonArrayItem(j.ClassSeverities, j.PredictionClass),
                j.Confidence,
                j.FinishedAtUtc))
            .ToList();

        return Ok(new DashboardDto(
            studiesThisMonth,
            TrendPct(studiesThisMonth, studiesLastMonth),
            analysesThisMonth,
            TrendPct(analysesThisMonth, analysesLastMonth),
            inProgress,
            activeUsers,
            recentStudies,
            recentAnalyses));
    }

    /// <summary>Month-over-month change in percent; 0 when there is nothing to compare with.</summary>
    public static int TrendPct(int current, int previous) =>
        previous == 0 ? 0 : (int)Math.Round((current - previous) * 100.0 / previous);

    /// <summary>Reads item <paramref name="index"/> of a JSON string array stored on the model, if any.</summary>
    private static string? JsonArrayItem(string? json, int? index)
    {
        if (string.IsNullOrWhiteSpace(json) || index is not int i || i < 0)
            return null;
        try
        {
            var items = JsonSerializer.Deserialize<string[]>(json);
            return items is not null && i < items.Length ? items[i] : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
