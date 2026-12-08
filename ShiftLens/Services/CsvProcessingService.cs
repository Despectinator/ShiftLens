using System.Globalization;
using System.Text;
using CsvHelper;
using CsvHelper.Configuration;
using ShiftLens.Models;
using ShiftLens.Services.Interfaces;

namespace ShiftLens.Services;

public sealed class CsvProcessingService : ICsvProcessingService
{
    private static readonly HashSet<string> MissingTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "", "null", "na", "n/a", "nan", "none", "nil"
    };

    public async Task<CsvValidationResult> ParseAndValidateAsync(
        Stream csvStream,
        string datasetName,
        long fileSizeBytes,
        long maxAllowedBytes = 25 * 1024 * 1024,
        CancellationToken cancellationToken = default)
    {
        var result = new CsvValidationResult();

        if (csvStream is null)
        {
            result.Errors.Add($"No stream provided for '{datasetName}'.");
            return result;
        }

        if (fileSizeBytes <= 0)
        {
            result.Errors.Add($"'{datasetName}' is empty (0 bytes). Upload a non-empty UTF-8 CSV file.");
            return result;
        }

        if (fileSizeBytes > maxAllowedBytes)
        {
            result.Errors.Add(
                $"'{datasetName}' ({fileSizeBytes / (1024d * 1024d):F2} MB) exceeds the {maxAllowedBytes / (1024d * 1024d):F0} MB limit.");
            return result;
        }

        using var buffer = new MemoryStream();
        await csvStream.CopyToAsync(buffer, cancellationToken);
        buffer.Position = 0;

        if (buffer.Length == 0)
        {
            result.Errors.Add($"'{datasetName}' contains no readable bytes.");
            return result;
        }

        int malformedRecordCount = 0;
        int inconsistentRowCount = 0;

        var config = new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            HasHeaderRecord = true,
            DetectDelimiter = false,
            Delimiter = ",",
            TrimOptions = TrimOptions.None,
            IgnoreBlankLines = false,
            MissingFieldFound = null,
            BadDataFound = _ => { malformedRecordCount++; }
        };

        using var reader = new StreamReader(buffer, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
        using var csv = new CsvReader(reader, config);

        bool hasFirstRow;
        try
        {
            hasFirstRow = await csv.ReadAsync();
        }
        catch (Exception ex)
        {
            result.Errors.Add($"Unable to read CSV header from '{datasetName}': {ex.Message}");
            return result;
        }

        if (!hasFirstRow)
        {
            result.Errors.Add($"'{datasetName}' is empty and contains no header row.");
            return result;
        }

        try
        {
            csv.ReadHeader();
        }
        catch (Exception ex)
        {
            result.Errors.Add($"Header parsing failed for '{datasetName}': {ex.Message}");
            return result;
        }

        var rawHeaders = csv.HeaderRecord;
        if (rawHeaders is null || rawHeaders.Length == 0)
        {
            result.Errors.Add($"'{datasetName}' does not contain a valid header row.");
            return result;
        }

        var headers = new List<string>(rawHeaders.Length);
        var seenHeaders = new HashSet<string>(StringComparer.Ordinal);
        var duplicateHeaders = new HashSet<string>(StringComparer.Ordinal);

        for (int i = 0; i < rawHeaders.Length; i++)
        {
            var header = rawHeaders[i];
            if (string.IsNullOrWhiteSpace(header))
            {
                result.Errors.Add($"'{datasetName}' contains an empty or whitespace-only column header at column index {i + 1}.");
                continue;
            }

            if (!seenHeaders.Add(header))
            {
                duplicateHeaders.Add(header);
            }

            headers.Add(header);
        }

        if (duplicateHeaders.Count > 0)
        {
            result.Errors.Add(
                $"'{datasetName}' contains duplicate column header(s): {string.Join(", ", duplicateHeaders)}. Column names must be unique.");
        }

        if (result.Errors.Count > 0)
        {
            return result;
        }

        var columnStorage = headers.ToDictionary(h => h, _ => new List<string?>(), StringComparer.Ordinal);
        int expectedFieldCount = headers.Count;
        int rowCount = 0;

        while (true)
        {
            bool readOk;
            try
            {
                readOk = await csv.ReadAsync();
            }
            catch (CsvHelper.ReaderException ex)
            {
                malformedRecordCount++;
                if (malformedRecordCount <= 3)
                {
                    result.Warnings.Add($"Skipped malformed record near row {rowCount + 2} in '{datasetName}': {ex.Message}");
                }
                continue;
            }

            if (!readOk)
            {
                break;
            }

            cancellationToken.ThrowIfCancellationRequested();

            int actualCount = csv.Parser.Count;

            if (actualCount != expectedFieldCount)
            {
                inconsistentRowCount++;
            }

            for (int colIdx = 0; colIdx < expectedFieldCount; colIdx++)
            {
                string? rawValue = colIdx < actualCount && csv.TryGetField<string>(colIdx, out var fieldVal)
                    ? fieldVal
                    : null;

                string? normalized = NormalizeMissingValue(rawValue);
                columnStorage[headers[colIdx]].Add(normalized);
            }

            rowCount++;
        }

        if (rowCount == 0)
        {
            result.Errors.Add($"'{datasetName}' contains a valid header row but 0 data rows.");
            return result;
        }

        if (inconsistentRowCount > 0)
        {
            result.Warnings.Add(
                $"Detected {inconsistentRowCount} row(s) in '{datasetName}' where field count differed from header count ({expectedFieldCount}). Missing trailing fields were treated as null.");
        }

        if (malformedRecordCount > 0)
        {
            result.Warnings.Add(
                $"Detected {malformedRecordCount} malformed CSV record event(s) in '{datasetName}'. Verify quoting and delimiters if counts look unexpected.");
        }

        result.Dataset = new ParsedDataset
        {
            DatasetName = datasetName,
            FileSizeBytes = fileSizeBytes,
            TotalRows = rowCount,
            TotalColumns = headers.Count,
            Headers = headers,
            Columns = columnStorage.ToDictionary(
                kvp => kvp.Key,
                kvp => (IReadOnlyList<string?>)kvp.Value,
                StringComparer.Ordinal),
            InconsistentRowCount = inconsistentRowCount,
            MalformedRecordCount = malformedRecordCount,
            Warnings = result.Warnings.ToList()
        };

        return result;
    }

    private static string? NormalizeMissingValue(string? value)
    {
        if (value is null)
        {
            return null;
        }

        var trimmed = value.Trim();
        return MissingTokens.Contains(trimmed) ? null : trimmed;
    }
}
