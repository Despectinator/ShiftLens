using ShiftLens.Models;
using ShiftLens.Services.Interfaces;

namespace ShiftLens.Services;

public sealed class AnalysisService : IAnalysisService
{
    private readonly ICsvProcessingService _csvService;
    private readonly IProfilingService _profilingService;
    private readonly ISchemaComparisonService _schemaComparisonService;
    private readonly IDriftDetectionService _driftDetectionService;
    private readonly ISampleDataService _sampleDataService;

    private readonly object _historyLock = new();
    private readonly List<AnalysisSessionResult> _sessionHistory = new();

    public AnalysisService(
        ICsvProcessingService csvService,
        IProfilingService profilingService,
        ISchemaComparisonService schemaComparisonService,
        IDriftDetectionService driftDetectionService,
        ISampleDataService sampleDataService)
    {
        _csvService = csvService;
        _profilingService = profilingService;
        _schemaComparisonService = schemaComparisonService;
        _driftDetectionService = driftDetectionService;
        _sampleDataService = sampleDataService;
    }

    public Task<AnalysisSessionResult> RunAnalysisAsync(
        ParsedDataset baseline,
        ParsedDataset incoming,
        AnalysisConfiguration configuration,
        AnalysisSourceType sourceType,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var baselineProfile = _profilingService.ProfileDataset(baseline);
        var incomingProfile = _profilingService.ProfileDataset(incoming);

        var schemaComparison = _schemaComparisonService.CompareSchemas(
            baselineProfile,
            incomingProfile,
            configuration.EnableRenameSuggestions);

        var (columnDrifts, findings) = _driftDetectionService.AnalyzeDrift(
            baseline,
            incoming,
            baselineProfile,
            incomingProfile,
            schemaComparison,
            configuration);

        int highCount = findings.Count(f => f.Severity == DriftSeverity.High);
        int moderateCount = findings.Count(f => f.Severity == DriftSeverity.Moderate);
        int lowCount = findings.Count(f => f.Severity == DriftSeverity.Low);
        int changedColumns = columnDrifts.Count(c => c.ChangeStatus != ColumnChangeStatus.Stable);

        string overallAssessment = BuildOverallAssessment(
            schemaComparison,
            changedColumns,
            columnDrifts.Count,
            highCount,
            moderateCount);

        var result = new AnalysisSessionResult
        {
            Id = Guid.NewGuid(),
            AnalysisName = configuration.AnalysisName.Trim(),
            Notes = string.IsNullOrWhiteSpace(configuration.Notes) ? null : configuration.Notes.Trim(),
            CreatedAtUtc = DateTime.UtcNow,
            SourceType = sourceType,
            Configuration = new AnalysisConfiguration
            {
                AnalysisName = configuration.AnalysisName,
                Notes = configuration.Notes,
                HistogramBinCount = configuration.HistogramBinCount,
                ModeratePsiThreshold = configuration.ModeratePsiThreshold,
                HighPsiThreshold = configuration.HighPsiThreshold,
                MissingPercentageAlertThreshold = configuration.MissingPercentageAlertThreshold,
                MaxCategoriesToDisplay = configuration.MaxCategoriesToDisplay,
                EnableRenameSuggestions = configuration.EnableRenameSuggestions,
                SmoothingEpsilon = configuration.SmoothingEpsilon
            },
            BaselineProfile = baselineProfile,
            IncomingProfile = incomingProfile,
            SchemaComparison = schemaComparison,
            ColumnDrifts = columnDrifts,
            Findings = findings,
            ComparedColumnsCount = columnDrifts.Count,
            ChangedColumnsCount = changedColumns,
            HighSeverityCount = highCount,
            ModerateSeverityCount = moderateCount,
            LowSeverityCount = lowCount,
            OverallAssessment = overallAssessment
        };

        lock (_historyLock)
        {
            _sessionHistory.Insert(0, result);
        }

        return Task.FromResult(result);
    }

    public async Task<AnalysisSessionResult> RunDemoAnalysisAsync(CancellationToken cancellationToken = default)
    {
        var (baselineBytes, incomingBytes) = await _sampleDataService.GenerateDemoDatasetsAsync(cancellationToken);

        using var baseStream = new MemoryStream(baselineBytes);
        using var incStream = new MemoryStream(incomingBytes);

        var baseValidation = await _csvService.ParseAndValidateAsync(
            baseStream, "baseline_transactions.csv", baselineBytes.LongLength, cancellationToken: cancellationToken);
        var incValidation = await _csvService.ParseAndValidateAsync(
            incStream, "incoming_transactions.csv", incomingBytes.LongLength, cancellationToken: cancellationToken);

        if (!baseValidation.IsValid || !incValidation.IsValid)
        {
            var errors = baseValidation.Errors.Concat(incValidation.Errors);
            throw new InvalidOperationException($"Demo dataset validation failed: {string.Join(" | ", errors)}");
        }

        var config = new AnalysisConfiguration
        {
            AnalysisName = $"Demo Transaction Drift ({DateTime.Now:HH:mm:ss})",
            Notes = "Synthetic transaction comparison generated by SampleDataService and processed through the live C# engine."
        };

        return await RunAnalysisAsync(
            baseValidation.Dataset!,
            incValidation.Dataset!,
            config,
            AnalysisSourceType.DemoDataset,
            cancellationToken);
    }

    public IReadOnlyList<AnalysisSessionResult> GetSessionHistory()
    {
        lock (_historyLock)
        {
            return _sessionHistory.ToList();
        }
    }

    public AnalysisSessionResult? GetAnalysisById(Guid id)
    {
        lock (_historyLock)
        {
            return _sessionHistory.FirstOrDefault(r => r.Id == id);
        }
    }

    private static string BuildOverallAssessment(
        SchemaComparisonResult schema,
        int changedColumns,
        int totalColumns,
        int highCount,
        int moderateCount)
    {
        if (highCount > 0)
        {
            return $"Significant changes detected: {highCount} high-severity and {moderateCount} moderate-severity findings across {changedColumns} of {totalColumns} evaluated columns. Prioritize investigating high-severity distribution, missingness, or schema shifts before relying on downstream assumptions.";
        }

        if (moderateCount > 0 || changedColumns > 0)
        {
            return $"Moderate changes observed: {moderateCount} moderate-severity finding(s) across {changedColumns} of {totalColumns} columns. Review flagged columns to verify expected seasonal or business mix changes.";
        }

        return $"Incoming dataset aligns closely with baseline across all {totalColumns} evaluated columns (row delta: {schema.RowCountDelta:+0;-0;0}). No significant drift or quality degradation detected under current thresholds.";
    }
}