using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CsvHelper;
using ShiftLens.Models;
using ShiftLens.Services.Interfaces;

namespace ShiftLens.Services;

public sealed class ReportExportService : IReportExportService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public byte[] ExportJsonReport(AnalysisSessionResult result)
    {
        var payload = new
        {
            product = "ShiftLens",
            tagline = "Understand what changed. Know what matters.",
            exportedAtUtc = DateTime.UtcNow,
            metadata = new
            {
                result.Id,
                result.AnalysisName,
                result.Notes,
                result.CreatedAtUtc,
                result.SourceType,
                result.IsDemo,
                result.Disclaimer
            },
            configuration = result.Configuration,
            summary = new
            {
                baselineDataset = result.BaselineProfile.DatasetName,
                incomingDataset = result.IncomingProfile.DatasetName,
                result.SchemaComparison.BaselineRowCount,
                result.SchemaComparison.IncomingRowCount,
                result.ComparedColumnsCount,
                result.ChangedColumnsCount,
                result.HighSeverityCount,
                result.ModerateSeverityCount,
                result.LowSeverityCount,
                result.OverallAssessment
            },
            datasetProfiles = new
            {
                baseline = result.BaselineProfile,
                incoming = result.IncomingProfile
            },
            schemaComparison = result.SchemaComparison,
            columnDrifts = result.ColumnDrifts,
            findings = result.Findings
        };

        return JsonSerializer.SerializeToUtf8Bytes(payload, JsonOptions);
    }

    public byte[] ExportCsvComparisonReport(AnalysisSessionResult result)
    {
        using var memoryStream = new MemoryStream();
        using var writer = new StreamWriter(memoryStream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), leaveOpen: true);
        using var csv = new CsvWriter(writer, CultureInfo.InvariantCulture);

        WriteKeyValue(csv, "Product", "ShiftLens");
        WriteKeyValue(csv, "AnalysisName", result.AnalysisName);
        WriteKeyValue(csv, "CreatedAtUtc", result.CreatedAtUtc.ToString("O", CultureInfo.InvariantCulture));
        WriteKeyValue(csv, "SourceType", result.SourceType.ToString());
        WriteKeyValue(csv, "BaselineDataset", $"{result.BaselineProfile.DatasetName} ({result.BaselineProfile.TotalRows} rows, {result.BaselineProfile.TotalColumns} cols)");
        WriteKeyValue(csv, "IncomingDataset", $"{result.IncomingProfile.DatasetName} ({result.IncomingProfile.TotalRows} rows, {result.IncomingProfile.TotalColumns} cols)");
        WriteKeyValue(csv, "OverallAssessment", result.OverallAssessment);
        csv.NextRecord();

        string[] headers =
        {
            "ColumnName",
            "BaselineType",
            "IncomingType",
            "ChangeStatus",
            "OverallSeverity",
            "BaselineMissingPct",
            "IncomingMissingPct",
            "MissingDeltaPP",
            "PsiScore",
            "PsiSeverity",
            "BaselineStatsSummary",
            "IncomingStatsSummary",
            "QualityFlags",
            "Explanation",
            "RecommendedInvestigation"
        };

        foreach (var h in headers)
        {
            csv.WriteField(h);
        }
        csv.NextRecord();

        foreach (var col in result.ColumnDrifts)
        {
            result.BaselineProfile.ColumnLookup.TryGetValue(col.ColumnName, out var baseCol);
            result.IncomingProfile.ColumnLookup.TryGetValue(col.ColumnName, out var incCol);

            csv.WriteField(col.ColumnName);
            csv.WriteField(col.BaselineType?.ToString() ?? "Absent");
            csv.WriteField(col.IncomingType?.ToString() ?? "Absent");
            csv.WriteField(col.ChangeStatus.ToString());
            csv.WriteField(col.OverallSeverity.ToString());
            csv.WriteField(col.BaselineMissingPercentage?.ToString("F2", CultureInfo.InvariantCulture) ?? "");
            csv.WriteField(col.IncomingMissingPercentage?.ToString("F2", CultureInfo.InvariantCulture) ?? "");
            csv.WriteField(col.MissingPercentageDelta?.ToString("F2", CultureInfo.InvariantCulture) ?? "");
            csv.WriteField(col.PsiScore?.ToString("F4", CultureInfo.InvariantCulture) ?? "");
            csv.WriteField(col.PsiSeverity?.ToString() ?? "");
            csv.WriteField(FormatProfileSummary(baseCol));
            csv.WriteField(FormatProfileSummary(incCol));
            csv.WriteField(string.Join("; ", col.QualityFlags));
            csv.WriteField(col.Explanation);
            csv.WriteField(col.RecommendedInvestigation);
            csv.NextRecord();
        }

        writer.Flush();
        return memoryStream.ToArray();
    }

    private static void WriteKeyValue(CsvWriter csv, string key, string value)
    {
        csv.WriteField(key);
        csv.WriteField(value);
        csv.NextRecord();
    }

    private static string FormatProfileSummary(ColumnProfile? profile)
    {
        if (profile is null) return "Absent";

        if (profile.NumericStats is { } n)
        {
            return $"Mean={n.Mean:F2}; Median={n.Median:F2}; SD={n.StandardDeviation:F2}; Min={n.Min:F2}; Max={n.Max:F2}";
        }

        if (profile.CategoricalStats is { } c)
        {
            return $"Unique={c.UniqueCount}; Dominant={c.DominantCategory ?? "N/A"} ({c.DominantPercentage:F1}%)";
        }

        if (profile.DateStats is { } d)
        {
            return $"Range={d.MinDate:yyyy-MM-dd}..{d.MaxDate:yyyy-MM-dd} ({d.SpanDays:F0}d)";
        }

        if (profile.TextStats is { } t)
        {
            return $"Distinct={profile.DistinctCount}; AvgLen={t.AverageLength:F1} (Min={t.MinLength}, Max={t.MaxLength})";
        }

        return $"Distinct={profile.DistinctCount}; NonNull={profile.NonNullCount}";
    }
}