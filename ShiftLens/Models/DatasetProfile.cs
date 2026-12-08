namespace ShiftLens.Models;

public sealed class DatasetProfile
{
    public required string DatasetName { get; init; }
    public required long FileSizeBytes { get; init; }
    public required int TotalRows { get; init; }
    public required int TotalColumns { get; init; }
    public required long TotalCells { get; init; }
    public required long TotalMissingCells { get; init; }
    public required double OverallMissingPercentage { get; init; }
    public required IReadOnlyList<ColumnProfile> Columns { get; init; }
    public required IReadOnlyDictionary<string, ColumnProfile> ColumnLookup { get; init; }
    public required IReadOnlyList<string> Warnings { get; init; }
}