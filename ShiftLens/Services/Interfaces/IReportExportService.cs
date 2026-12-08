using ShiftLens.Models;

namespace ShiftLens.Services.Interfaces;

public interface IReportExportService
{
    byte[] ExportJsonReport(AnalysisSessionResult result);
    byte[] ExportCsvComparisonReport(AnalysisSessionResult result);
}