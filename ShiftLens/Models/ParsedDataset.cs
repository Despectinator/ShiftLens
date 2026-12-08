namespace ShiftLens.Models;

public sealed class ParsedDataset
{
    public required string DatasetName { get; init; }
    public required long FileSizeBytes { get; init; }
    public required int TotalRows { get; init; }
    public required int TotalColumns { get; init; }
    public required IReadOnlyList<string> Headers { get; init; }
    public required IReadOnlyDictionary<string, IReadOnlyList<string?>> Columns { get; init; }
    public required int InconsistentRowCount { get; init; }
    public required int MalformedRecordCount { get; init; }
    public required IReadOnlyList<string> Warnings { get; init; }
}

public sealed class CsvValidationResult
{
    public bool IsValid => Errors.Count == 0 && Dataset is not null;
    public List<string> Errors { get; } = new();
    public List<string> Warnings { get; } = new();
    public ParsedDataset? Dataset { get; set; }
}