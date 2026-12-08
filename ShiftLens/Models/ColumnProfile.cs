namespace ShiftLens.Models;

public sealed class ColumnProfile
{
    public required string ColumnName { get; init; }
    public required InferredDataType InferredType { get; init; }
    public required int TotalCount { get; init; }
    public required int NonNullCount { get; init; }
    public required int MissingCount { get; init; }
    public required double MissingPercentage { get; init; }
    public required int DistinctCount { get; init; }
    public NumericColumnStats? NumericStats { get; init; }
    public CategoricalColumnStats? CategoricalStats { get; init; }
    public DateColumnStats? DateStats { get; init; }
    public TextColumnStats? TextStats { get; init; }
}

public sealed class NumericColumnStats
{
    public required int ValidCount { get; init; }
    public required int InvalidNumericCount { get; init; }
    public required double Min { get; init; }
    public required double Max { get; init; }
    public required double Mean { get; init; }
    public required double Median { get; init; }
    public required double StandardDeviation { get; init; }
    public required double P10 { get; init; }
    public required double P25 { get; init; }
    public required double P75 { get; init; }
    public required double P90 { get; init; }
    public required double Iqr { get; init; }
    public required int OutlierCount { get; init; }
    public required bool IsConstant { get; init; }
}

public sealed class CategoricalColumnStats
{
    public required int UniqueCount { get; init; }
    public string? DominantCategory { get; init; }
    public int DominantFrequency { get; init; }
    public double DominantPercentage { get; init; }
    public required IReadOnlyList<CategoryFrequency> Categories { get; init; }
}

public sealed class CategoryFrequency
{
    public required string Category { get; init; }
    public required int Count { get; init; }
    public required double Percentage { get; init; }
}

public sealed class DateColumnStats
{
    public required DateTime MinDate { get; init; }
    public required DateTime MaxDate { get; init; }
    public required double SpanDays { get; init; }
}

public sealed class TextColumnStats
{
    public required int MinLength { get; init; }
    public required int MaxLength { get; init; }
    public required double AverageLength { get; init; }
}