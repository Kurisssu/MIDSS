namespace Midss.Core.Contracts.Dashboard;

/// <summary>Home-page summary for the current user's scope (one institution, or all for SuperAdmin).</summary>
public sealed record DashboardDto(
    int StudiesThisMonth,
    int StudiesTrendPct,
    int AiAnalysesThisMonth,
    int AiAnalysesTrendPct,
    int InProgress,
    int? ActiveUsers,
    IReadOnlyList<RecentStudyDto> RecentStudies,
    IReadOnlyList<RecentAnalysisDto> RecentAnalyses);

/// <summary>A study recently added to the platform.</summary>
public sealed record RecentStudyDto(
    string OrthancStudyId,
    string? PatientName,
    string? PatientId,
    IReadOnlyList<string> Modalities,
    DateTime AddedAtUtc,
    int SeriesCount);

/// <summary>A recently completed AI analysis.</summary>
public sealed record RecentAnalysisDto(
    Guid JobId,
    string ModelName,
    string StudyLabel,
    int? PredictionClass,
    string? PredictedClassName,
    string? Severity,
    decimal? Confidence,
    DateTime FinishedAtUtc);
