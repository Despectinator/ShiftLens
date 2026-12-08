namespace ShiftLens.Models;

public sealed class SchemaComparisonResult
{
    public required int BaselineRowCount { get; init; }
    public required int IncomingRowCount { get; init; }
    public required int RowCountDelta { get; init; }
    public required double RowCountDeltaPercentage { get; init; }
    public required int BaselineColumnCount { get; init; }
    public required int IncomingColumnCount { get; init; }
    public required IReadOnlyList<string> AddedColumns { get; init; }
    public required IReadOnlyList<string> RemovedColumns { get; init; }
    public required IReadOnlyList<string> TypeChangedColumns { get; init; }
    public required IReadOnlyList<string> MatchedColumns { get; init; }
    public required IReadOnlyList<RenameSuggestion> PossibleRenames { get; init; }
    public required IReadOnlyList<SchemaComparisonEntry> Entries { get; init; }
}

public sealed class SchemaComparisonEntry
{
    public required string ColumnName { get; init; }
    public InferredDataType? BaselineType { get; init; }
    public InferredDataType? IncomingType { get; init; }
    public required SchemaChangeStatus Status { get; init; }
    public required string Details { get; init; }
}

public sealed class RenameSuggestion
{
    public required string BaselineColumnName { get; init; }
    public required string IncomingColumnName { get; init; }
    public required double ConfidenceScore { get; init; }
    public required string Rationale { get; init; }
}