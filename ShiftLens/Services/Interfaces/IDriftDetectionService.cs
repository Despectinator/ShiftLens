using ShiftLens.Models;

namespace ShiftLens.Services.Interfaces;

public interface IDriftDetectionService
{
    (IReadOnlyList<ColumnDriftResult> ColumnDrifts, IReadOnlyList<DriftFinding> Findings) AnalyzeDrift(
        ParsedDataset baselineData,
        ParsedDataset incomingData,
        DatasetProfile baselineProfile,
        DatasetProfile incomingProfile,
        SchemaComparisonResult schemaComparison,
        AnalysisConfiguration configuration);
}