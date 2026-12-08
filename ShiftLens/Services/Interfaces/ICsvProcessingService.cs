using ShiftLens.Models;

namespace ShiftLens.Services.Interfaces;

public interface ICsvProcessingService
{
    Task<CsvValidationResult> ParseAndValidateAsync(
        Stream csvStream,
        string datasetName,
        long fileSizeBytes,
        long maxAllowedBytes = 25 * 1024 * 1024,
        CancellationToken cancellationToken = default);
}