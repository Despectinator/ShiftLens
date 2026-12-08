using System.Globalization;
using ShiftLens.Models;
using ShiftLens.Services.Interfaces;

namespace ShiftLens.Services;

public sealed class ProfilingService : IProfilingService
{
    public DatasetProfile ProfileDataset(ParsedDataset dataset)
    {
        var profiles = new List<ColumnProfile>(dataset.TotalColumns);
        long totalMissingCells = 0;

        foreach (var header in dataset.Headers)
        {
            var values = dataset.Columns[header];
            var profile = ProfileColumn(header, values);
            profiles.Add(profile);
            totalMissingCells += profile.MissingCount;
        }

        long totalCells = (long)dataset.TotalRows * dataset.TotalColumns;
        double overallMissingPct = totalCells > 0
            ? (double)totalMissingCells / totalCells * 100.0
            : 0.0;

        return new DatasetProfile
        {
            DatasetName = dataset.DatasetName,
            FileSizeBytes = dataset.FileSizeBytes,
            TotalRows = dataset.TotalRows,
            TotalColumns = dataset.TotalColumns,
            TotalCells = totalCells,
            TotalMissingCells = totalMissingCells,
            OverallMissingPercentage = overallMissingPct,
            Columns = profiles,
            ColumnLookup = profiles.ToDictionary(c => c.ColumnName, StringComparer.Ordinal),
            Warnings = dataset.Warnings
        };
    }

    private static ColumnProfile ProfileColumn(string columnName, IReadOnlyList<string?> values)
    {
        int totalCount = values.Count;
        var nonNullValues = new List<string>(totalCount);

        for (int i = 0; i < totalCount; i++)
        {
            var v = values[i];
            if (v is not null)
            {
                nonNullValues.Add(v);
            }
        }

        int nonNullCount = nonNullValues.Count;
        int missingCount = totalCount - nonNullCount;
        double missingPercentage = totalCount > 0 ? (double)missingCount / totalCount * 100.0 : 0.0;
        int distinctCount = nonNullValues.Distinct(StringComparer.Ordinal).Count();

        var inferredType = InferType(nonNullValues);

        NumericColumnStats? numericStats = null;
        CategoricalColumnStats? categoricalStats = null;
        DateColumnStats? dateStats = null;
        TextColumnStats? textStats = null;

        switch (inferredType)
        {
            case InferredDataType.Numeric:
                numericStats = ComputeNumericStats(nonNullValues);
                break;
            case InferredDataType.Categorical:
                categoricalStats = ComputeCategoricalStats(nonNullValues);
                break;
            case InferredDataType.Date:
                dateStats = ComputeDateStats(nonNullValues);
                break;
            case InferredDataType.Text:
                textStats = ComputeTextStats(nonNullValues);
                break;
        }

        return new ColumnProfile
        {
            ColumnName = columnName,
            InferredType = inferredType,
            TotalCount = totalCount,
            NonNullCount = nonNullCount,
            MissingCount = missingCount,
            MissingPercentage = missingPercentage,
            DistinctCount = distinctCount,
            NumericStats = numericStats,
            CategoricalStats = categoricalStats,
            DateStats = dateStats,
            TextStats = textStats
        };
    }

    private static InferredDataType InferType(IReadOnlyList<string> nonNullValues)
    {
        if (nonNullValues.Count == 0)
        {
            return InferredDataType.Empty;
        }

        int numericCount = 0;
        int dateCount = 0;
        var distinct = new HashSet<string>(StringComparer.Ordinal);
        long totalLength = 0;

        foreach (var raw in nonNullValues)
        {
            distinct.Add(raw);
            totalLength += raw.Length;

            if (TryParseFiniteDouble(raw, out _))
            {
                numericCount++;
            }
            else if (TryParseDate(raw, out _))
            {
                dateCount++;
            }
        }

        double numericRatio = (double)numericCount / nonNullValues.Count;
        if (numericRatio >= 0.90)
        {
            return InferredDataType.Numeric;
        }

        double dateRatio = (double)dateCount / nonNullValues.Count;
        if (dateRatio >= 0.90)
        {
            return InferredDataType.Date;
        }

        double distinctRatio = (double)distinct.Count / nonNullValues.Count;
        double avgLength = (double)totalLength / nonNullValues.Count;

        if (distinct.Count <= 50 || (distinctRatio <= 0.40 && avgLength <= 64.0))
        {
            return InferredDataType.Categorical;
        }

        return InferredDataType.Text;
    }

    public static bool TryParseFiniteDouble(string? raw, out double value)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            value = 0;
            return false;
        }

        return double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
               && double.IsFinite(value);
    }

    private static bool TryParseDate(string raw, out DateTime dt)
    {
        return DateTime.TryParse(
            raw,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AllowWhiteSpaces,
            out dt);
    }

    private static NumericColumnStats ComputeNumericStats(IReadOnlyList<string> nonNullValues)
    {
        var numbers = new List<double>(nonNullValues.Count);
        int invalidCount = 0;

        foreach (var raw in nonNullValues)
        {
            if (TryParseFiniteDouble(raw, out var d))
            {
                numbers.Add(d);
            }
            else
            {
                invalidCount++;
            }
        }

        if (numbers.Count == 0)
        {
            return new NumericColumnStats
            {
                ValidCount = 0,
                InvalidNumericCount = invalidCount,
                Min = 0,
                Max = 0,
                Mean = 0,
                Median = 0,
                StandardDeviation = 0,
                P10 = 0,
                P25 = 0,
                P75 = 0,
                P90 = 0,
                Iqr = 0,
                OutlierCount = 0,
                IsConstant = true
            };
        }

        numbers.Sort();
        int n = numbers.Count;

        double min = numbers[0];
        double max = numbers[n - 1];
        double sum = 0;
        for (int i = 0; i < n; i++)
        {
            sum += numbers[i];
        }
        double mean = sum / n;

        double stdDev = 0;
        if (n > 1)
        {
            double sumSq = 0;
            for (int i = 0; i < n; i++)
            {
                double diff = numbers[i] - mean;
                sumSq += diff * diff;
            }
            stdDev = Math.Sqrt(sumSq / (n - 1));
        }

        double p10 = ComputePercentile(numbers, 0.10);
        double p25 = ComputePercentile(numbers, 0.25);
        double median = ComputePercentile(numbers, 0.50);
        double p75 = ComputePercentile(numbers, 0.75);
        double p90 = ComputePercentile(numbers, 0.90);
        double iqr = p75 - p25;

        double lowerFence = p25 - 1.5 * iqr;
        double upperFence = p75 + 1.5 * iqr;
        int outlierCount = 0;
        if (iqr > 0)
        {
            for (int i = 0; i < n; i++)
            {
                if (numbers[i] < lowerFence || numbers[i] > upperFence)
                {
                    outlierCount++;
                }
            }
        }

        return new NumericColumnStats
        {
            ValidCount = n,
            InvalidNumericCount = invalidCount,
            Min = min,
            Max = max,
            Mean = mean,
            Median = median,
            StandardDeviation = stdDev,
            P10 = p10,
            P25 = p25,
            P75 = p75,
            P90 = p90,
            Iqr = iqr,
            OutlierCount = outlierCount,
            IsConstant = Math.Abs(max - min) < 1e-12
        };
    }

    private static double ComputePercentile(IReadOnlyList<double> sortedValues, double percentile)
    {
        if (sortedValues.Count == 0) return 0;
        if (sortedValues.Count == 1) return sortedValues[0];

        double index = percentile * (sortedValues.Count - 1);
        int lower = (int)Math.Floor(index);
        int upper = (int)Math.Ceiling(index);

        if (lower == upper)
        {
            return sortedValues[lower];
        }

        double weight = index - lower;
        return sortedValues[lower] * (1.0 - weight) + sortedValues[upper] * weight;
    }

    private static CategoricalColumnStats ComputeCategoricalStats(IReadOnlyList<string> nonNullValues)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var val in nonNullValues)
        {
            counts[val] = counts.TryGetValue(val, out int current) ? current + 1 : 1;
        }

        int total = nonNullValues.Count;
        var ordered = counts
            .OrderByDescending(kvp => kvp.Value)
            .ThenBy(kvp => kvp.Key, StringComparer.Ordinal)
            .Select(kvp => new CategoryFrequency
            {
                Category = kvp.Key,
                Count = kvp.Value,
                Percentage = total > 0 ? (double)kvp.Value / total * 100.0 : 0.0
            })
            .ToList();

        var dominant = ordered.FirstOrDefault();

        return new CategoricalColumnStats
        {
            UniqueCount = ordered.Count,
            DominantCategory = dominant?.Category,
            DominantFrequency = dominant?.Count ?? 0,
            DominantPercentage = dominant?.Percentage ?? 0.0,
            Categories = ordered
        };
    }

    private static DateColumnStats? ComputeDateStats(IReadOnlyList<string> nonNullValues)
    {
        var dates = new List<DateTime>(nonNullValues.Count);
        foreach (var raw in nonNullValues)
        {
            if (TryParseDate(raw, out var dt))
            {
                dates.Add(dt);
            }
        }

        if (dates.Count == 0)
        {
            return null;
        }

        DateTime min = dates.Min();
        DateTime max = dates.Max();

        return new DateColumnStats
        {
            MinDate = min,
            MaxDate = max,
            SpanDays = (max - min).TotalDays
        };
    }

    private static TextColumnStats? ComputeTextStats(IReadOnlyList<string> nonNullValues)
    {
        if (nonNullValues.Count == 0)
        {
            return null;
        }

        int minLen = int.MaxValue;
        int maxLen = 0;
        long totalLen = 0;

        foreach (var s in nonNullValues)
        {
            int len = s.Length;
            if (len < minLen) minLen = len;
            if (len > maxLen) maxLen = len;
            totalLen += len;
        }

        return new TextColumnStats
        {
            MinLength = minLen,
            MaxLength = maxLen,
            AverageLength = (double)totalLen / nonNullValues.Count
        };
    }
}