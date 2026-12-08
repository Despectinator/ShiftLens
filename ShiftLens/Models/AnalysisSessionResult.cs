namespace ShiftLens.Models;

public sealed class AnalysisSessionResult
{
    public required Guid Id { get; init; }
    public required string AnalysisName { get; init; }
    public string? Notes { get; init; }
    public required DateTime CreatedAtUtc { get; init; }
    public required AnalysisSourceType SourceType { get; init; }
    public bool IsDemo => SourceType == AnalysisSourceType.DemoDataset;
    public required AnalysisConfiguration Configuration { get; init; }

    public required DatasetProfile BaselineProfile { get; init; }
    public required DatasetProfile IncomingProfile { get; init; }
    public required SchemaComparisonResult SchemaComparison { get; init; }
    public required IReadOnlyList<ColumnDriftResult> ColumnDrifts { get; init; }
    public required IReadOnlyList<DriftFinding> Findings { get; init; }

    public required int ComparedColumnsCount { get; init; }
    public required int ChangedColumnsCount { get; init; }
    public required int HighSeverityCount { get; init; }
    public required int ModerateSeverityCount { get; init; }
    public required int LowSeverityCount { get; init; }
    public required string OverallAssessment { get; init; }

    public string Disclaimer { get; init; } =
        "Important: Statistical drift and data-quality shifts are diagnostic indicators requiring investigation—they do not automatically prove model failure or business loss.";
}