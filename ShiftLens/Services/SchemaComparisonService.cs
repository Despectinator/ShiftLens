using ShiftLens.Models;
using ShiftLens.Services.Interfaces;

namespace ShiftLens.Services;

public sealed class SchemaComparisonService : ISchemaComparisonService
{
    public SchemaComparisonResult CompareSchemas(
        DatasetProfile baseline,
        DatasetProfile incoming,
        bool enableRenameSuggestions)
    {
        var baselineNames = baseline.Columns.Select(c => c.ColumnName).ToList();
        var incomingNames = incoming.Columns.Select(c => c.ColumnName).ToList();

        var baselineSet = new HashSet<string>(baselineNames, StringComparer.Ordinal);
        var incomingSet = new HashSet<string>(incomingNames, StringComparer.Ordinal);

        var matched = baselineNames.Where(incomingSet.Contains).ToList();
        var removed = baselineNames.Where(name => !incomingSet.Contains(name)).ToList();
        var added = incomingNames.Where(name => !baselineSet.Contains(name)).ToList();
        var typeChanged = new List<string>();
        var entries = new List<SchemaComparisonEntry>();

        foreach (var colName in matched)
        {
            var baseCol = baseline.ColumnLookup[colName];
            var incCol = incoming.ColumnLookup[colName];

            bool typesDiffer = baseCol.InferredType != incCol.InferredType
                               && baseCol.InferredType != InferredDataType.Empty
                               && incCol.InferredType != InferredDataType.Empty;

            if (typesDiffer)
            {
                typeChanged.Add(colName);
                entries.Add(new SchemaComparisonEntry
                {
                    ColumnName = colName,
                    BaselineType = baseCol.InferredType,
                    IncomingType = incCol.InferredType,
                    Status = SchemaChangeStatus.TypeChanged,
                    Details = $"Inferred type shifted from {baseCol.InferredType} to {incCol.InferredType}."
                });
            }
            else
            {
                entries.Add(new SchemaComparisonEntry
                {
                    ColumnName = colName,
                    BaselineType = baseCol.InferredType,
                    IncomingType = incCol.InferredType,
                    Status = SchemaChangeStatus.Unchanged,
                    Details = "Present in both datasets with compatible inferred type."
                });
            }
        }

        var possibleRenames = enableRenameSuggestions
            ? SuggestPossibleRenames(baseline, incoming, removed, added)
            : Array.Empty<RenameSuggestion>();

        foreach (var colName in removed)
        {
            var baseCol = baseline.ColumnLookup[colName];
            var rename = possibleRenames.FirstOrDefault(r => r.BaselineColumnName == colName);

            entries.Add(new SchemaComparisonEntry
            {
                ColumnName = colName,
                BaselineType = baseCol.InferredType,
                IncomingType = null,
                Status = rename is not null ? SchemaChangeStatus.PossibleRename : SchemaChangeStatus.Removed,
                Details = rename is not null
                    ? $"Missing from incoming dataset. Possible rename candidate: '{rename.IncomingColumnName}' (suggestion only, {rename.ConfidenceScore:P0} similarity)."
                    : "Column exists in baseline but is absent from incoming dataset."
            });
        }

        foreach (var colName in added)
        {
            var incCol = incoming.ColumnLookup[colName];
            var rename = possibleRenames.FirstOrDefault(r => r.IncomingColumnName == colName);

            entries.Add(new SchemaComparisonEntry
            {
                ColumnName = colName,
                BaselineType = null,
                IncomingType = incCol.InferredType,
                Status = rename is not null ? SchemaChangeStatus.PossibleRename : SchemaChangeStatus.Added,
                Details = rename is not null
                    ? $"New in incoming dataset. Possible rename of baseline '{rename.BaselineColumnName}' (suggestion only, {rename.ConfidenceScore:P0} similarity)."
                    : "New column added in incoming dataset."
            });
        }

        int rowDelta = incoming.TotalRows - baseline.TotalRows;
        double rowDeltaPct = baseline.TotalRows > 0
            ? (double)rowDelta / baseline.TotalRows * 100.0
            : 0.0;

        return new SchemaComparisonResult
        {
            BaselineRowCount = baseline.TotalRows,
            IncomingRowCount = incoming.TotalRows,
            RowCountDelta = rowDelta,
            RowCountDeltaPercentage = rowDeltaPct,
            BaselineColumnCount = baseline.TotalColumns,
            IncomingColumnCount = incoming.TotalColumns,
            AddedColumns = added,
            RemovedColumns = removed,
            TypeChangedColumns = typeChanged,
            MatchedColumns = matched,
            PossibleRenames = possibleRenames,
            Entries = entries
        };
    }

    private static IReadOnlyList<RenameSuggestion> SuggestPossibleRenames(
        DatasetProfile baseline,
        DatasetProfile incoming,
        IReadOnlyList<string> removed,
        IReadOnlyList<string> added)
    {
        if (removed.Count == 0 || added.Count == 0)
        {
            return Array.Empty<RenameSuggestion>();
        }

        var candidates = new List<RenameSuggestion>();

        foreach (var oldName in removed)
        {
            var oldCol = baseline.ColumnLookup[oldName];
            foreach (var newName in added)
            {
                var newCol = incoming.ColumnLookup[newName];
                double nameSimilarity = ComputeNormalizedSimilarity(NormalizeName(oldName), NormalizeName(newName));
                bool sameType = oldCol.InferredType == newCol.InferredType;

                double score = sameType ? nameSimilarity * 0.85 + 0.15 : nameSimilarity * 0.75;
                if (score >= 0.55)
                {
                    candidates.Add(new RenameSuggestion
                    {
                        BaselineColumnName = oldName,
                        IncomingColumnName = newName,
                        ConfidenceScore = Math.Min(score, 0.99),
                        Rationale = sameType
                            ? $"Similar column name ({nameSimilarity:P0}) and matching inferred type ({oldCol.InferredType})."
                            : $"Similar column name ({nameSimilarity:P0}), though inferred types differ ({oldCol.InferredType} vs {newCol.InferredType})."
                    });
                }
            }
        }

        var selected = new List<RenameSuggestion>();
        var usedOld = new HashSet<string>(StringComparer.Ordinal);
        var usedNew = new HashSet<string>(StringComparer.Ordinal);

        foreach (var candidate in candidates.OrderByDescending(c => c.ConfidenceScore))
        {
            if (usedOld.Add(candidate.BaselineColumnName) && usedNew.Add(candidate.IncomingColumnName))
            {
                selected.Add(candidate);
            }
        }

        return selected;
    }

    private static string NormalizeName(string name)
    {
        return new string(name.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
    }

    private static double ComputeNormalizedSimilarity(string a, string b)
    {
        if (string.IsNullOrEmpty(a) && string.IsNullOrEmpty(b)) return 1.0;
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return 0.0;
        if (a == b) return 1.0;

        int distance = LevenshteinDistance(a, b);
        int maxLen = Math.Max(a.Length, b.Length);
        return 1.0 - (double)distance / maxLen;
    }

    private static int LevenshteinDistance(string source, string target)
    {
        var dp = new int[source.Length + 1, target.Length + 1];
        for (int i = 0; i <= source.Length; i++) dp[i, 0] = i;
        for (int j = 0; j <= target.Length; j++) dp[0, j] = j;

        for (int i = 1; i <= source.Length; i++)
        {
            for (int j = 1; j <= target.Length; j++)
            {
                int cost = source[i - 1] == target[j - 1] ? 0 : 1;
                dp[i, j] = Math.Min(
                    Math.Min(dp[i - 1, j] + 1, dp[i, j - 1] + 1),
                    dp[i - 1, j - 1] + cost);
            }
        }

        return dp[source.Length, target.Length];
    }
}