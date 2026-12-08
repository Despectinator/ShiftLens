using ShiftLens.Models;

namespace ShiftLens.Services.Interfaces;

public interface IAnalysisService
{
    Task<AnalysisSessionResult> RunAnalysisAsync(
        ParsedDataset baseline,
        ParsedDataset incoming,
        AnalysisConfiguration configuration,
        AnalysisSourceType sourceType,
        CancellationToken cancellationToken = default);

    Task<AnalysisSessionResult> RunDemoAnalysisAsync(CancellationToken cancellationToken = default);

    IReadOnlyList<AnalysisSessionResult> GetSessionHistory();
    AnalysisSessionResult? GetAnalysisById(Guid id);
}