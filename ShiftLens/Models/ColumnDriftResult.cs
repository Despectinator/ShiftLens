namespace ShiftLens.Models;

public sealed class ColumnDriftResult
{
    public required string ColumnName { get; init; }
    public InferredDataType? BaselineType { get; init; }
    public InferredDataType? IncomingType { get; init; }
    public required ColumnChangeStatus ChangeStatus { get; init; }
    public required DriftSeverity OverallSeverity { get; init; }

    public double? BaselineMissingPercentage { get; init; }
    public double? IncomingMissingPercentage { get; init; }
    public double? MissingPercentageDelta { get; init; }

    public double? PsiScore { get; init; }
    public DriftSeverity? PsiSeverity { get; init; }
    public bool IsPsiApplicable { get; init; }
    public required string DriftMetricDisplay { get; init; }

    public double? MeanDelta { get; init; }
    public double? StdDevDelta { get; init; }
    public bool RangeExpanded { get; init; }
    public bool PotentialOutlierShift { get; init; }
    public bool CategoryDiversityReduced { get; init; }

    public required IReadOnlyList<HistogramBinComparison> HistogramBins { get; init; }
    public required IReadOnlyList<CategoryComparison> CategoryComparisons { get; init; }
    public required IReadOnlyList<string> NewCategories { get; init; }
    public required IReadOnlyList<string> DisappearedCategories { get; init; }
    public required IReadOnlyList<string> QualityFlags { get; init; }

    public required string Explanation { get; init; }
    public required string RecommendedInvestigation { get; init; }
}

public sealed class HistogramBinComparison
{
    public required int BinIndex { get; init; }
    public required double LowerBound { get; init; }
    public required double UpperBound { get; init; }
    public required string Label { get; init; }
    public required int BaselineCount { get; init; }
    public required int IncomingCount { get; init; }
    public required double BaselinePercentage { get; init; }
    public required double IncomingPercentage { get; init; }
    public required double PsiContribution { get; init; }
}

public sealed class CategoryComparison
{
    public required string Category { get; init; }
    public required int BaselineCount { get; init; }
    public required int IncomingCount { get; init; }
    public required double BaselinePercentage { get; init; }
    public required double IncomingPercentage { get; init; }
    public required double PercentagePointDelta { get; init; }
    public required double PsiContribution { get; init; }
    public required bool IsNew { get; init; }
    public required bool IsDisappeared { get; init; }
}