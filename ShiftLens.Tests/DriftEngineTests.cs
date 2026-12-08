using System.Text;
using ShiftLens.Models;
using ShiftLens.Services;
using Xunit;

namespace ShiftLens.Tests;

public sealed class DriftEngineTests
{
    private readonly CsvProcessingService _csv = new();
    private readonly ProfilingService _profiling = new();
    private readonly SchemaComparisonService _schema = new();
    private readonly DriftDetectionService _drift = new();

    [Fact]
    public async Task IdenticalDatasets_ProduceNearZeroPsiAndLowSeverity()
    {
        string csv = BuildCsv(
            "amount,category",
            Enumerable.Range(1, 100).Select(i => $"{i * 2.5},{(i % 2 == 0 ? "A" : "B")}"));

        var (baseline, incoming) = await ParsePairAsync(csv, csv);
        var result = Analyze(baseline, incoming);

        Assert.Equal(0, result.HighCount);
        Assert.All(result.Drifts, d =>
        {
            Assert.Equal(DriftSeverity.Low, d.OverallSeverity);
            Assert.True((d.PsiScore ?? 0) < 0.001);
        });
    }

    [Fact]
    public async Task NumericalDistributionShift_DetectsHighPsi()
    {
        var baseRows = Enumerable.Range(0, 200).Select(i => $"{10 + (i % 15)}");
        var incRows = Enumerable.Range(0, 200).Select(i => $"{85 + (i % 15)}");

        var (baseline, incoming) = await ParsePairAsync(
            BuildCsv("score", baseRows),
            BuildCsv("score", incRows));

        var result = Analyze(baseline, incoming);
        var scoreDrift = Assert.Single(result.Drifts);

        Assert.True(scoreDrift.PsiScore >= 0.25);
        Assert.Equal(DriftSeverity.High, scoreDrift.PsiSeverity);
        Assert.Equal(DriftSeverity.High, scoreDrift.OverallSeverity);
        Assert.NotEmpty(scoreDrift.HistogramBins);
    }

    [Fact]
    public async Task CategoricalZeroFrequencyAndNewCategory_HandledSafelyWithSmoothing()
    {
        var baseRows = Enumerable.Repeat("card", 80).Concat(Enumerable.Repeat("paypal", 20));
        var incRows = Enumerable.Repeat("card", 50)
            .Concat(Enumerable.Repeat("digital_wallet", 45))
            .Concat(Enumerable.Repeat("paypal", 5));

        var (baseline, incoming) = await ParsePairAsync(
            BuildCsv("method", baseRows),
            BuildCsv("method", incRows));

        var result = Analyze(baseline, incoming);
        var catDrift = Assert.Single(result.Drifts);

        Assert.True(catDrift.PsiScore.HasValue && double.IsFinite(catDrift.PsiScore.Value));
        Assert.Contains("digital_wallet", catDrift.NewCategories);
        Assert.Equal(DriftSeverity.High, catDrift.OverallSeverity);
    }

    [Fact]
    public async Task MissingValueIncrease_FlagsQualityDegradation()
    {
        var baseRows = Enumerable.Range(0, 100).Select(i => $"val_{i % 5}");
        var incRows = Enumerable.Range(0, 100).Select(i => i < 25 ? "" : $"val_{i % 5}");

        var (baseline, incoming) = await ParsePairAsync(
            BuildCsv("region", baseRows),
            BuildCsv("region", incRows));

        var result = Analyze(baseline, incoming);
        var drift = Assert.Single(result.Drifts);

        Assert.True(drift.MissingPercentageDelta >= 24.9);
        Assert.Equal(DriftSeverity.High, drift.OverallSeverity);
        Assert.Contains(result.Findings, f => f.Category.Contains("Missingness"));
    }

    [Fact]
    public async Task SchemaAdditionsAndRemovals_DetectedAndClassified()
    {
        string baseCsv = BuildCsv("id,old_col,shared", new[] { "A1,10,X", "A2,20,Y" });
        string incCsv = BuildCsv("id,shared,new_col", new[] { "A1,X,99", "A2,Y,88" });

        var (baseline, incoming) = await ParsePairAsync(baseCsv, incCsv);
        var result = Analyze(baseline, incoming);

        Assert.Contains("new_col", result.Schema.AddedColumns);
        Assert.Contains("old_col", result.Schema.RemovedColumns);
        Assert.Contains(result.Drifts, d => d.ColumnName == "old_col" && d.ChangeStatus == ColumnChangeStatus.Removed);
        Assert.Contains(result.Drifts, d => d.ColumnName == "new_col" && d.ChangeStatus == ColumnChangeStatus.Added);
    }

    [Fact]
    public async Task ConstantNumericalAndEmptyColumns_DoNotThrowOrProduceNaN()
    {
        string baseCsv = BuildCsv("const_col,empty_col", Enumerable.Repeat("42,", 25));
        string incCsv = BuildCsv("const_col,empty_col", Enumerable.Repeat("42,", 25));

        var (baseline, incoming) = await ParsePairAsync(baseCsv, incCsv);
        var result = Analyze(baseline, incoming);

        var constCol = result.Drifts.Single(d => d.ColumnName == "const_col");
        var emptyCol = result.Drifts.Single(d => d.ColumnName == "empty_col");

        Assert.Equal(0.0, constCol.PsiScore);
        Assert.Equal(DriftSeverity.Low, constCol.OverallSeverity);
        Assert.Equal(InferredDataType.Empty, emptyCol.BaselineType);
        Assert.Null(emptyCol.PsiScore);
    }

    [Fact]
    public async Task MalformedAndInconsistentCsv_ProducesWarningsWithoutCrashing()
    {
        string malformedCsv = "a,b,c\n1,2,3\n4,5\n6,7,8,9\n";
        byte[] bytes = Encoding.UTF8.GetBytes(malformedCsv);
        using var stream = new MemoryStream(bytes);

        var validation = await _csv.ParseAndValidateAsync(stream, "malformed.csv", bytes.Length);

        Assert.True(validation.IsValid);
        Assert.NotNull(validation.Dataset);
        Assert.Equal(2, validation.Dataset!.InconsistentRowCount);
        Assert.NotEmpty(validation.Warnings);
    }

    [Fact]
    public async Task DuplicateHeaders_RejectedWithClearError()
    {
        string dupCsv = "a,b,a\n1,2,3\n";
        byte[] bytes = Encoding.UTF8.GetBytes(dupCsv);
        using var stream = new MemoryStream(bytes);

        var validation = await _csv.ParseAndValidateAsync(stream, "dup.csv", bytes.Length);

        Assert.False(validation.IsValid);
        Assert.Contains(validation.Errors, e => e.Contains("duplicate", StringComparison.OrdinalIgnoreCase));
    }

    private async Task<(ParsedDataset Baseline, ParsedDataset Incoming)> ParsePairAsync(string baseText, string incText)
    {
        var bBytes = Encoding.UTF8.GetBytes(baseText);
        var iBytes = Encoding.UTF8.GetBytes(incText);

        using var bStream = new MemoryStream(bBytes);
        using var iStream = new MemoryStream(iBytes);

        var bRes = await _csv.ParseAndValidateAsync(bStream, "baseline.csv", bBytes.Length);
        var iRes = await _csv.ParseAndValidateAsync(iStream, "incoming.csv", iBytes.Length);

        Assert.True(bRes.IsValid, string.Join("; ", bRes.Errors));
        Assert.True(iRes.IsValid, string.Join("; ", iRes.Errors));
        return (bRes.Dataset!, iRes.Dataset!);
    }

    private (SchemaComparisonResult Schema, IReadOnlyList<ColumnDriftResult> Drifts, IReadOnlyList<DriftFinding> Findings, int HighCount)
        Analyze(ParsedDataset baseline, ParsedDataset incoming)
    {
        var baseProfile = _profiling.ProfileDataset(baseline);
        var incProfile = _profiling.ProfileDataset(incoming);
        var schema = _schema.CompareSchemas(baseProfile, incProfile, enableRenameSuggestions: true);
        var config = new AnalysisConfiguration();
        var (drifts, findings) = _drift.AnalyzeDrift(baseline, incoming, baseProfile, incProfile, schema, config);
        return (schema, drifts, findings, findings.Count(f => f.Severity == DriftSeverity.High));
    }

    private static string BuildCsv(string header, IEnumerable<string> rows)
    {
        var sb = new StringBuilder();
        sb.AppendLine(header);
        foreach (var row in rows)
        {
            sb.AppendLine(row);
        }
        return sb.ToString();
    }
}