using System.Text;
using System.Text.Json;
using ShiftLens.Models;
using ShiftLens.Services;
using Xunit;

namespace ShiftLens.Tests;

public sealed class WorkflowAndExportTests
{
    [Fact]
    public async Task DemoWorkflow_EndToEnd_GeneratesRealisticFindingsHistoryAndExports()
    {
        var csv = new CsvProcessingService();
        var profiling = new ProfilingService();
        var schema = new SchemaComparisonService();
        var drift = new DriftDetectionService();
        var sample = new SampleDataService();
        var analysisService = new AnalysisService(csv, profiling, schema, drift, sample);
        var exportService = new ReportExportService();

        var session = await analysisService.RunDemoAnalysisAsync();

        Assert.True(session.IsDemo);
        Assert.Single(analysisService.GetSessionHistory());
        Assert.NotNull(analysisService.GetAnalysisById(session.Id));

        Assert.Contains(session.ColumnDrifts, c => c.ColumnName == "transaction_amount" && c.OverallSeverity == DriftSeverity.High);
        Assert.Contains(session.ColumnDrifts, c => c.ColumnName == "customer_age" && (c.MissingPercentageDelta ?? 0) >= 5.0);
        Assert.Contains(session.ColumnDrifts, c => c.ColumnName == "payment_method" && c.NewCategories.Contains("digital_wallet"));

        byte[] jsonBytes = exportService.ExportJsonReport(session);
        using var jsonDoc = JsonDocument.Parse(jsonBytes);
        Assert.Equal("ShiftLens", jsonDoc.RootElement.GetProperty("product").GetString());
        Assert.True(jsonDoc.RootElement.GetProperty("findings").GetArrayLength() > 0);
        Assert.True(jsonDoc.RootElement.GetProperty("datasetProfiles").TryGetProperty("baseline", out _));

        byte[] csvBytes = exportService.ExportCsvComparisonReport(session);
        string csvText = Encoding.UTF8.GetString(csvBytes);
        Assert.Contains("transaction_amount", csvText);
        Assert.Contains("payment_method", csvText);
        Assert.Contains("BaselineStatsSummary", csvText);
    }
}