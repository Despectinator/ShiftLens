using System.Globalization;
using ShiftLens.Models;
using ShiftLens.Services.Interfaces;

namespace ShiftLens.Services;

public sealed class DriftDetectionService : IDriftDetectionService
{
    public (IReadOnlyList<ColumnDriftResult> ColumnDrifts, IReadOnlyList<DriftFinding> Findings) AnalyzeDrift(
        ParsedDataset baselineData,
        ParsedDataset incomingData,
        DatasetProfile baselineProfile,
        DatasetProfile incomingProfile,
        SchemaComparisonResult schemaComparison,
        AnalysisConfiguration configuration)
    {
        var columnDrifts = new List<ColumnDriftResult>();
        var findings = new List<DriftFinding>();
        int findingSeq = 1;

        foreach (var colName in schemaComparison.MatchedColumns)
        {
            var baseProfile = baselineProfile.ColumnLookup[colName];
            var incProfile = incomingProfile.ColumnLookup[colName];
            var baseRaw = baselineData.Columns[colName];
            var incRaw = incomingData.Columns[colName];

            var driftResult = EvaluateMatchedColumn(
                colName,
                baseRaw,
                incRaw,
                baseProfile,
                incProfile,
                configuration,
                findings,
                ref findingSeq);

            columnDrifts.Add(driftResult);
        }

        foreach (var addedCol in schemaComparison.AddedColumns)
        {
            var incCol = incomingProfile.ColumnLookup[addedCol];
            var rename = schemaComparison.PossibleRenames.FirstOrDefault(r => r.IncomingColumnName == addedCol);

            string whatChanged = rename is not null
                ? $"Column '{addedCol}' appeared in incoming data and may correspond to removed baseline column '{rename.BaselineColumnName}'."
                : $"Column '{addedCol}' ({incCol.InferredType}) was added in the incoming dataset and was not present in baseline.";

            string investigation = rename is not null
                ? $"Confirm whether '{rename.BaselineColumnName}' was renamed to '{addedCol}' upstream, and update schema mappings if intentional."
                : $"Verify whether '{addedCol}' is an intentional schema addition and whether downstream consumers support it.";

            columnDrifts.Add(new ColumnDriftResult
            {
                ColumnName = addedCol,
                BaselineType = null,
                IncomingType = incCol.InferredType,
                ChangeStatus = ColumnChangeStatus.Added,
                OverallSeverity = DriftSeverity.Moderate,
                BaselineMissingPercentage = null,
                IncomingMissingPercentage = incCol.MissingPercentage,
                MissingPercentageDelta = null,
                PsiScore = null,
                PsiSeverity = null,
                IsPsiApplicable = false,
                DriftMetricDisplay = "Schema: Added",
                HistogramBins = Array.Empty<HistogramBinComparison>(),
                CategoryComparisons = Array.Empty<CategoryComparison>(),
                NewCategories = Array.Empty<string>(),
                DisappearedCategories = Array.Empty<string>(),
                QualityFlags = new[] { "Added column" },
                Explanation = whatChanged,
                RecommendedInvestigation = investigation
            });

            findings.Add(new DriftFinding
            {
                Id = $"F-{findingSeq++:D3}",
                ColumnName = addedCol,
                Category = "Schema Change",
                Severity = DriftSeverity.Moderate,
                Title = $"New column '{addedCol}' introduced",
                WhatChanged = whatChanged,
                RelevantMetric = $"Type: {incCol.InferredType} | Missing: {incCol.MissingPercentage:F1}%",
                WhyItMatters = "Unannounced schema additions can alter feature pipelines or indicate upstream export changes.",
                RecommendedInvestigation = investigation
            });
        }

        foreach (var removedCol in schemaComparison.RemovedColumns)
        {
            var baseCol = baselineProfile.ColumnLookup[removedCol];
            var rename = schemaComparison.PossibleRenames.FirstOrDefault(r => r.BaselineColumnName == removedCol);

            string whatChanged = rename is not null
                ? $"Column '{removedCol}' is missing from incoming data; '{rename.IncomingColumnName}' is a suggested rename candidate ({rename.ConfidenceScore:P0} similarity)."
                : $"Column '{removedCol}' ({baseCol.InferredType}) was present in baseline but removed from incoming data.";

            string investigation = rename is not null
                ? $"Check if '{removedCol}' was renamed to '{rename.IncomingColumnName}' in the source extract or ETL pipeline."
                : $"Confirm whether '{removedCol}' was intentionally deprecated or dropped due to an upstream extraction failure.";

            columnDrifts.Add(new ColumnDriftResult
            {
                ColumnName = removedCol,
                BaselineType = baseCol.InferredType,
                IncomingType = null,
                ChangeStatus = ColumnChangeStatus.Removed,
                OverallSeverity = DriftSeverity.High,
                BaselineMissingPercentage = baseCol.MissingPercentage,
                IncomingMissingPercentage = null,
                MissingPercentageDelta = null,
                PsiScore = null,
                PsiSeverity = null,
                IsPsiApplicable = false,
                DriftMetricDisplay = "Schema: Removed",
                HistogramBins = Array.Empty<HistogramBinComparison>(),
                CategoryComparisons = Array.Empty<CategoryComparison>(),
                NewCategories = Array.Empty<string>(),
                DisappearedCategories = Array.Empty<string>(),
                QualityFlags = new[] { "Removed column" },
                Explanation = whatChanged,
                RecommendedInvestigation = investigation
            });

            findings.Add(new DriftFinding
            {
                Id = $"F-{findingSeq++:D3}",
                ColumnName = removedCol,
                Category = "Schema Change",
                Severity = DriftSeverity.High,
                Title = $"Expected column '{removedCol}' is missing",
                WhatChanged = whatChanged,
                RelevantMetric = $"Baseline Type: {baseCol.InferredType}",
                WhyItMatters = "Missing expected columns can break downstream queries, scoring pipelines, or reporting schemas.",
                RecommendedInvestigation = investigation
            });
        }

        return (
            columnDrifts.OrderByDescending(c => c.OverallSeverity).ThenByDescending(c => c.PsiScore ?? -1).ToList(),
            findings.OrderByDescending(f => f.Severity).ThenBy(f => f.ColumnName, StringComparer.Ordinal).ToList()
        );
    }

    private static ColumnDriftResult EvaluateMatchedColumn(
        string colName,
        IReadOnlyList<string?> baseRaw,
        IReadOnlyList<string?> incRaw,
        ColumnProfile baseProfile,
        ColumnProfile incProfile,
        AnalysisConfiguration config,
        List<DriftFinding> findings,
        ref int findingSeq)
    {
        double missingDelta = incProfile.MissingPercentage - baseProfile.MissingPercentage;
        var qualityFlags = new List<string>();
        DriftSeverity overallSeverity = DriftSeverity.Low;
        ColumnChangeStatus changeStatus = ColumnChangeStatus.Stable;

        DriftSeverity missingSeverity = EvaluateMissingSeverity(missingDelta, config.MissingPercentageAlertThreshold);
        if (missingSeverity > DriftSeverity.Low)
        {
            overallSeverity = MaxSeverity(overallSeverity, missingSeverity);
            changeStatus = ColumnChangeStatus.QualityDegraded;
            qualityFlags.Add($"Missing rate +{missingDelta:F1} pp");

            findings.Add(new DriftFinding
            {
                Id = $"F-{findingSeq++:D3}",
                ColumnName = colName,
                Category = "Data Quality (Missingness)",
                Severity = missingSeverity,
                Title = $"Missing values increased in '{colName}'",
                WhatChanged = $"Missing rate increased from {baseProfile.MissingPercentage:F1}% to {incProfile.MissingPercentage:F1}% (+{missingDelta:F1} percentage points).",
                RelevantMetric = $"Missing Delta: +{missingDelta:F1}%",
                WhyItMatters = "Rising null rates reduce usable sample coverage and can introduce bias or fallback-value distortion.",
                RecommendedInvestigation = $"Inspect upstream ingestion, null handling, or optional form/API fields populating '{colName}'."
            });
        }

        bool typeChanged = baseProfile.InferredType != incProfile.InferredType
                           && baseProfile.InferredType != InferredDataType.Empty
                           && incProfile.InferredType != InferredDataType.Empty;

        if (typeChanged)
        {
            overallSeverity = DriftSeverity.High;
            changeStatus = ColumnChangeStatus.SchemaChanged;
            qualityFlags.Add($"Type changed: {baseProfile.InferredType} -> {incProfile.InferredType}");

            findings.Add(new DriftFinding
            {
                Id = $"F-{findingSeq++:D3}",
                ColumnName = colName,
                Category = "Schema Change",
                Severity = DriftSeverity.High,
                Title = $"Data type changed for '{colName}'",
                WhatChanged = $"Inferred type shifted from {baseProfile.InferredType} in baseline to {incProfile.InferredType} in incoming.",
                RelevantMetric = $"{baseProfile.InferredType} -> {incProfile.InferredType}",
                WhyItMatters = "Type changes typically signal formatting regressions, corrupted records, or schema serialization mismatches.",
                RecommendedInvestigation = $"Inspect raw incoming values in '{colName}' for unexpected strings, symbols, or formatting shifts."
            });

            return new ColumnDriftResult
            {
                ColumnName = colName,
                BaselineType = baseProfile.InferredType,
                IncomingType = incProfile.InferredType,
                ChangeStatus = ColumnChangeStatus.SchemaChanged,
                OverallSeverity = DriftSeverity.High,
                BaselineMissingPercentage = baseProfile.MissingPercentage,
                IncomingMissingPercentage = incProfile.MissingPercentage,
                MissingPercentageDelta = missingDelta,
                PsiScore = null,
                PsiSeverity = null,
                IsPsiApplicable = false,
                DriftMetricDisplay = "Type Changed",
                HistogramBins = Array.Empty<HistogramBinComparison>(),
                CategoryComparisons = Array.Empty<CategoryComparison>(),
                NewCategories = Array.Empty<string>(),
                DisappearedCategories = Array.Empty<string>(),
                QualityFlags = qualityFlags,
                Explanation = $"Inferred type changed from {baseProfile.InferredType} to {incProfile.InferredType}, preventing direct distributional comparison.",
                RecommendedInvestigation = $"Verify upstream formatting and parsing logic for '{colName}'."
            };
        }

        if (baseProfile.InferredType == InferredDataType.Numeric && incProfile.InferredType == InferredDataType.Numeric)
        {
            return EvaluateNumericColumn(
                colName, baseRaw, incRaw, baseProfile, incProfile, config,
                missingDelta, qualityFlags, overallSeverity, changeStatus, findings, ref findingSeq);
        }

        if (baseProfile.InferredType == InferredDataType.Categorical && incProfile.InferredType == InferredDataType.Categorical)
        {
            return EvaluateCategoricalColumn(
                colName, baseProfile, incProfile, config,
                missingDelta, qualityFlags, overallSeverity, changeStatus, findings, ref findingSeq);
        }

        string summaryExplanation = BuildNonDistributionalExplanation(baseProfile, incProfile, missingDelta);
        return new ColumnDriftResult
        {
            ColumnName = colName,
            BaselineType = baseProfile.InferredType,
            IncomingType = incProfile.InferredType,
            ChangeStatus = changeStatus,
            OverallSeverity = overallSeverity,
            BaselineMissingPercentage = baseProfile.MissingPercentage,
            IncomingMissingPercentage = incProfile.MissingPercentage,
            MissingPercentageDelta = missingDelta,
            PsiScore = null,
            PsiSeverity = null,
            IsPsiApplicable = false,
            DriftMetricDisplay = baseProfile.InferredType == InferredDataType.Empty ? "Empty Column" : $"N/A ({baseProfile.InferredType})",
            HistogramBins = Array.Empty<HistogramBinComparison>(),
            CategoryComparisons = Array.Empty<CategoryComparison>(),
            NewCategories = Array.Empty<string>(),
            DisappearedCategories = Array.Empty<string>(),
            QualityFlags = qualityFlags,
            Explanation = summaryExplanation,
            RecommendedInvestigation = overallSeverity == DriftSeverity.Low
                ? $"No immediate issues detected for '{colName}'. Continue routine monitoring."
                : $"Investigate missing-value or completeness changes in '{colName}'."
        };
    }

    private static ColumnDriftResult EvaluateNumericColumn(
        string colName,
        IReadOnlyList<string?> baseRaw,
        IReadOnlyList<string?> incRaw,
        ColumnProfile baseProfile,
        ColumnProfile incProfile,
        AnalysisConfiguration config,
        double missingDelta,
        List<string> qualityFlags,
        DriftSeverity overallSeverity,
        ColumnChangeStatus changeStatus,
        List<DriftFinding> findings,
        ref int findingSeq)
    {
        var baseNums = ExtractFiniteDoubles(baseRaw);
        var incNums = ExtractFiniteDoubles(incRaw);

        var bStats = baseProfile.NumericStats!;
        var iStats = incProfile.NumericStats!;

        double meanDelta = iStats.Mean - bStats.Mean;
        double stdDevDelta = iStats.StandardDeviation - bStats.StandardDeviation;

        double baseRange = bStats.Max - bStats.Min;
        bool rangeExpanded = baseRange > 0
            ? (iStats.Max > bStats.Max + 0.10 * baseRange || iStats.Min < bStats.Min - 0.10 * baseRange)
            : Math.Abs(iStats.Max - bStats.Max) > 1e-9 || Math.Abs(iStats.Min - bStats.Min) > 1e-9;

        double baseOutlierRate = bStats.ValidCount > 0 ? (double)bStats.OutlierCount / bStats.ValidCount : 0;
        double incOutlierRate = iStats.ValidCount > 0 ? (double)iStats.OutlierCount / iStats.ValidCount : 0;
        bool outlierShift = (incOutlierRate - baseOutlierRate) >= 0.03 && iStats.OutlierCount >= 3;

        if (rangeExpanded) qualityFlags.Add("Significant range expansion");
        if (outlierShift) qualityFlags.Add($"Outlier rate {baseOutlierRate:P1} -> {incOutlierRate:P1}");
        if (bStats.IsConstant && iStats.IsConstant && Math.Abs(bStats.Mean - iStats.Mean) < 1e-12)
        {
            qualityFlags.Add("Constant value across both datasets");
        }

        if (baseNums.Count == 0 || incNums.Count == 0)
        {
            overallSeverity = MaxSeverity(overallSeverity, DriftSeverity.High);
            return new ColumnDriftResult
            {
                ColumnName = colName,
                BaselineType = InferredDataType.Numeric,
                IncomingType = InferredDataType.Numeric,
                ChangeStatus = ColumnChangeStatus.QualityDegraded,
                OverallSeverity = overallSeverity,
                BaselineMissingPercentage = baseProfile.MissingPercentage,
                IncomingMissingPercentage = incProfile.MissingPercentage,
                MissingPercentageDelta = missingDelta,
                PsiScore = null,
                PsiSeverity = null,
                IsPsiApplicable = false,
                DriftMetricDisplay = "Insufficient Numeric Data",
                MeanDelta = meanDelta,
                StdDevDelta = stdDevDelta,
                RangeExpanded = rangeExpanded,
                PotentialOutlierShift = outlierShift,
                HistogramBins = Array.Empty<HistogramBinComparison>(),
                CategoryComparisons = Array.Empty<CategoryComparison>(),
                NewCategories = Array.Empty<string>(),
                DisappearedCategories = Array.Empty<string>(),
                QualityFlags = qualityFlags,
                Explanation = $"One dataset contains zero valid numeric values in '{colName}', so PSI cannot be calculated.",
                RecommendedInvestigation = $"Inspect '{colName}' for complete missingness or invalid numeric strings."
            };
        }

        var (psi, bins) = ComputeNumericPsi(baseNums, incNums, config.HistogramBinCount, config.SmoothingEpsilon);
        var psiSeverity = ClassifyPsi(psi, config);

        overallSeverity = MaxSeverity(overallSeverity, psiSeverity);
        if (psiSeverity > DriftSeverity.Low)
        {
            changeStatus = ColumnChangeStatus.Drifted;
        }
        else if (rangeExpanded || outlierShift)
        {
            overallSeverity = MaxSeverity(overallSeverity, DriftSeverity.Moderate);
            if (changeStatus == ColumnChangeStatus.Stable) changeStatus = ColumnChangeStatus.QualityDegraded;
        }

        string direction = meanDelta >= 0 ? "higher" : "lower";
        string explanation = psiSeverity switch
        {
            DriftSeverity.High =>
                $"'{colName}' shows a substantial distribution shift (PSI = {psi:F3}). Mean moved from {bStats.Mean:N2} to {iStats.Mean:N2} (shifting toward {direction} values), and median moved from {bStats.Median:N2} to {iStats.Median:N2}.",
            DriftSeverity.Moderate =>
                $"'{colName}' exhibits a moderate distribution shift (PSI = {psi:F3}). Mean changed from {bStats.Mean:N2} to {iStats.Mean:N2}.",
            _ =>
                $"'{colName}' remains statistically stable (PSI = {psi:F3}). Mean changed slightly from {bStats.Mean:N2} to {iStats.Mean:N2}."
        };

        string recommendation = psiSeverity switch
        {
            DriftSeverity.High =>
                $"Investigate whether the shift in '{colName}' reflects genuine behavioral or seasonal change, a new upstream data source, unit scaling changes, or a collection anomaly.",
            DriftSeverity.Moderate =>
                $"Monitor '{colName}' over upcoming batches and verify whether segment mix changes explain the {direction} shift.",
            _ =>
                rangeExpanded || outlierShift
                    ? $"Although PSI is low, inspect the range expansion or extreme values in '{colName}' for potential outliers."
                    : $"No distribution anomaly detected for '{colName}'."
        };

        if (psiSeverity > DriftSeverity.Low)
        {
            findings.Add(new DriftFinding
            {
                Id = $"F-{findingSeq++:D3}",
                ColumnName = colName,
                Category = "Numerical Distribution",
                Severity = psiSeverity,
                Title = $"{psiSeverity} numerical distribution shift in '{colName}'",
                WhatChanged = explanation,
                RelevantMetric = $"PSI = {psi:F3} (Mean: {bStats.Mean:N2} -> {iStats.Mean:N2}, SD: {bStats.StandardDeviation:N2} -> {iStats.StandardDeviation:N2})",
                WhyItMatters = "Substantial shifts in numeric feature distributions can alter aggregations, thresholds, and predictive behavior.",
                RecommendedInvestigation = recommendation
            });
        }
        else if (outlierShift || rangeExpanded)
        {
            findings.Add(new DriftFinding
            {
                Id = $"F-{findingSeq++:D3}",
                ColumnName = colName,
                Category = "Data Quality (Range / Outliers)",
                Severity = DriftSeverity.Moderate,
                Title = $"Range or outlier shift detected in '{colName}'",
                WhatChanged = $"Observed range shifted from [{bStats.Min:N2}, {bStats.Max:N2}] to [{iStats.Min:N2}, {iStats.Max:N2}]; outlier share moved from {baseOutlierRate:P1} to {incOutlierRate:P1}.",
                RelevantMetric = $"Range: [{iStats.Min:N2}, {iStats.Max:N2}] | Outliers: {iStats.OutlierCount}",
                WhyItMatters = "Extreme values can distort downstream averages and model inputs even when the central distribution stays stable.",
                RecommendedInvestigation = $"Inspect extreme records in '{colName}' to separate genuine edge cases from sensor/entry errors."
            });
        }

        return new ColumnDriftResult
        {
            ColumnName = colName,
            BaselineType = InferredDataType.Numeric,
            IncomingType = InferredDataType.Numeric,
            ChangeStatus = changeStatus,
            OverallSeverity = overallSeverity,
            BaselineMissingPercentage = baseProfile.MissingPercentage,
            IncomingMissingPercentage = incProfile.MissingPercentage,
            MissingPercentageDelta = missingDelta,
            PsiScore = psi,
            PsiSeverity = psiSeverity,
            IsPsiApplicable = true,
            DriftMetricDisplay = $"PSI = {psi:F3}",
            MeanDelta = meanDelta,
            StdDevDelta = stdDevDelta,
            RangeExpanded = rangeExpanded,
            PotentialOutlierShift = outlierShift,
            HistogramBins = bins,
            CategoryComparisons = Array.Empty<CategoryComparison>(),
            NewCategories = Array.Empty<string>(),
            DisappearedCategories = Array.Empty<string>(),
            QualityFlags = qualityFlags,
            Explanation = explanation,
            RecommendedInvestigation = recommendation
        };
    }

    private static ColumnDriftResult EvaluateCategoricalColumn(
        string colName,
        ColumnProfile baseProfile,
        ColumnProfile incProfile,
        AnalysisConfiguration config,
        double missingDelta,
        List<string> qualityFlags,
        DriftSeverity overallSeverity,
        ColumnChangeStatus changeStatus,
        List<DriftFinding> findings,
        ref int findingSeq)
    {
        var bCat = baseProfile.CategoricalStats!;
        var iCat = incProfile.CategoricalStats!;

        var baseMap = bCat.Categories.ToDictionary(c => c.Category, c => c.Count, StringComparer.Ordinal);
        var incMap = iCat.Categories.ToDictionary(c => c.Category, c => c.Count, StringComparer.Ordinal);

        var allCategories = baseMap.Keys.Union(incMap.Keys, StringComparer.Ordinal).ToList();
        var newCategories = incMap.Keys.Where(k => !baseMap.ContainsKey(k)).OrderBy(k => k, StringComparer.Ordinal).ToList();
        var disappearedCategories = baseMap.Keys.Where(k => !incMap.ContainsKey(k)).OrderBy(k => k, StringComparer.Ordinal).ToList();

        int baseTotal = baseProfile.NonNullCount;
        int incTotal = incProfile.NonNullCount;

        if (baseTotal == 0 || incTotal == 0)
        {
            overallSeverity = MaxSeverity(overallSeverity, DriftSeverity.High);
            return new ColumnDriftResult
            {
                ColumnName = colName,
                BaselineType = InferredDataType.Categorical,
                IncomingType = InferredDataType.Categorical,
                ChangeStatus = ColumnChangeStatus.QualityDegraded,
                OverallSeverity = overallSeverity,
                BaselineMissingPercentage = baseProfile.MissingPercentage,
                IncomingMissingPercentage = incProfile.MissingPercentage,
                MissingPercentageDelta = missingDelta,
                PsiScore = null,
                PsiSeverity = null,
                IsPsiApplicable = false,
                DriftMetricDisplay = "Insufficient Categorical Data",
                HistogramBins = Array.Empty<HistogramBinComparison>(),
                CategoryComparisons = Array.Empty<CategoryComparison>(),
                NewCategories = newCategories,
                DisappearedCategories = disappearedCategories,
                QualityFlags = qualityFlags,
                Explanation = $"One dataset has zero non-null categorical observations in '{colName}'.",
                RecommendedInvestigation = $"Inspect '{colName}' for complete missingness."
            };
        }

        int k = allCategories.Count;
        double eps = config.SmoothingEpsilon;

        var baseRawProps = new double[k];
        var incRawProps = new double[k];
        double baseNormSum = 0;
        double incNormSum = 0;

        for (int i = 0; i < k; i++)
        {
            string cat = allCategories[i];
            double p = Math.Max(baseMap.TryGetValue(cat, out int bc) ? (double)bc / baseTotal : 0.0, eps);
            double q = Math.Max(incMap.TryGetValue(cat, out int ic) ? (double)ic / incTotal : 0.0, eps);
            baseRawProps[i] = p;
            incRawProps[i] = q;
            baseNormSum += p;
            incNormSum += q;
        }

        double totalPsi = 0.0;
        var comparisons = new List<CategoryComparison>(k);

        for (int i = 0; i < k; i++)
        {
            string cat = allCategories[i];
            int bc = baseMap.TryGetValue(cat, out int bVal) ? bVal : 0;
            int ic = incMap.TryGetValue(cat, out int iVal) ? iVal : 0;

            double pNorm = baseRawProps[i] / baseNormSum;
            double qNorm = incRawProps[i] / incNormSum;
            double psiContrib = (qNorm - pNorm) * Math.Log(qNorm / pNorm);
            totalPsi += psiContrib;

            double bPct = (double)bc / baseTotal * 100.0;
            double iPct = (double)ic / incTotal * 100.0;

            comparisons.Add(new CategoryComparison
            {
                Category = cat,
                BaselineCount = bc,
                IncomingCount = ic,
                BaselinePercentage = bPct,
                IncomingPercentage = iPct,
                PercentagePointDelta = iPct - bPct,
                PsiContribution = psiContrib,
                IsNew = bc == 0 && ic > 0,
                IsDisappeared = bc > 0 && ic == 0
            });
        }

        comparisons = comparisons
            .OrderByDescending(c => Math.Abs(c.PercentagePointDelta))
            .ThenByDescending(c => c.IncomingCount + c.BaselineCount)
            .ToList();

        var psiSeverity = ClassifyPsi(totalPsi, config);
        overallSeverity = MaxSeverity(overallSeverity, psiSeverity);

        bool diversityReduced = (bCat.UniqueCount >= 3 && iCat.UniqueCount <= Math.Floor(bCat.UniqueCount * 0.65))
                                || (iCat.DominantPercentage - bCat.DominantPercentage >= 15.0);

        if (newCategories.Count > 0) qualityFlags.Add($"{newCategories.Count} new category(ies)");
        if (disappearedCategories.Count > 0) qualityFlags.Add($"{disappearedCategories.Count} disappeared category(ies)");
        if (diversityReduced) qualityFlags.Add("Reduced category diversity");

        if (psiSeverity > DriftSeverity.Low)
        {
            changeStatus = ColumnChangeStatus.Drifted;
        }
        else if (newCategories.Count > 0 || disappearedCategories.Count > 0 || diversityReduced)
        {
            overallSeverity = MaxSeverity(overallSeverity, DriftSeverity.Moderate);
            if (changeStatus == ColumnChangeStatus.Stable) changeStatus = ColumnChangeStatus.QualityDegraded;
        }

        var topMover = comparisons.FirstOrDefault();
        var details = new List<string>
        {
            $"Categorical PSI for '{colName}' is {totalPsi:F3}."
        };
        if (newCategories.Count > 0)
        {
            details.Add($"New categories appeared: {string.Join(", ", newCategories.Take(5))}.");
        }
        if (disappearedCategories.Count > 0)
        {
            details.Add($"Baseline categories disappeared: {string.Join(", ", disappearedCategories.Take(5))}.");
        }
        if (topMover is not null && Math.Abs(topMover.PercentagePointDelta) >= 1.0)
        {
            string sign = topMover.PercentagePointDelta >= 0 ? "+" : "";
            details.Add($"Largest share change: '{topMover.Category}' moved from {topMover.BaselinePercentage:F1}% to {topMover.IncomingPercentage:F1}% ({sign}{topMover.PercentagePointDelta:F1} pp).");
        }

        string explanation = string.Join(" ", details);
        string recommendation = (psiSeverity > DriftSeverity.Low || newCategories.Count > 0 || disappearedCategories.Count > 0)
            ? $"Verify whether new or shifted categories in '{colName}' reflect a real business rollout, taxonomy change, or unmapped upstream labels."
            : $"Category mix in '{colName}' remains stable.";

        if (psiSeverity > DriftSeverity.Low || newCategories.Count > 0 || disappearedCategories.Count > 0 || diversityReduced)
        {
            findings.Add(new DriftFinding
            {
                Id = $"F-{findingSeq++:D3}",
                ColumnName = colName,
                Category = "Categorical Distribution",
                Severity = overallSeverity,
                Title = $"{overallSeverity} categorical shift in '{colName}'",
                WhatChanged = explanation,
                RelevantMetric = $"PSI = {totalPsi:F3} | Unique: {bCat.UniqueCount} -> {iCat.UniqueCount}",
                WhyItMatters = "New labels, missing categories, or sharp share shifts can affect encoding pipelines, KPIs, and segment assumptions.",
                RecommendedInvestigation = recommendation
            });
        }

        return new ColumnDriftResult
        {
            ColumnName = colName,
            BaselineType = InferredDataType.Categorical,
            IncomingType = InferredDataType.Categorical,
            ChangeStatus = changeStatus,
            OverallSeverity = overallSeverity,
            BaselineMissingPercentage = baseProfile.MissingPercentage,
            IncomingMissingPercentage = incProfile.MissingPercentage,
            MissingPercentageDelta = missingDelta,
            PsiScore = totalPsi,
            PsiSeverity = psiSeverity,
            IsPsiApplicable = true,
            DriftMetricDisplay = $"PSI = {totalPsi:F3}",
            CategoryDiversityReduced = diversityReduced,
            HistogramBins = Array.Empty<HistogramBinComparison>(),
            CategoryComparisons = comparisons,
            NewCategories = newCategories,
            DisappearedCategories = disappearedCategories,
            QualityFlags = qualityFlags,
            Explanation = explanation,
            RecommendedInvestigation = recommendation
        };
    }

    public static (double Psi, IReadOnlyList<HistogramBinComparison> Bins) ComputeNumericPsi(
        IReadOnlyList<double> baselineValues,
        IReadOnlyList<double> incomingValues,
        int requestedBinCount,
        double smoothingEpsilon)
    {
        if (baselineValues.Count == 0 || incomingValues.Count == 0)
        {
            return (0.0, Array.Empty<HistogramBinComparison>());
        }

        double minVal = Math.Min(baselineValues.Min(), incomingValues.Min());
        double maxVal = Math.Max(baselineValues.Max(), incomingValues.Max());

        if (Math.Abs(maxVal - minVal) < 1e-12)
        {
            var singleBin = new HistogramBinComparison
            {
                BinIndex = 0,
                LowerBound = minVal,
                UpperBound = maxVal,
                Label = minVal.ToString("N2", CultureInfo.InvariantCulture),
                BaselineCount = baselineValues.Count,
                IncomingCount = incomingValues.Count,
                BaselinePercentage = 100.0,
                IncomingPercentage = 100.0,
                PsiContribution = 0.0
            };
            return (0.0, new[] { singleBin });
        }

        int binCount = Math.Clamp(requestedBinCount, 2, 50);
        double binWidth = (maxVal - minVal) / binCount;

        var baseCounts = new int[binCount];
        var incCounts = new int[binCount];

        foreach (double v in baselineValues)
        {
            int idx = (int)Math.Floor((v - minVal) / binWidth);
            if (idx >= binCount) idx = binCount - 1;
            if (idx < 0) idx = 0;
            baseCounts[idx]++;
        }

        foreach (double v in incomingValues)
        {
            int idx = (int)Math.Floor((v - minVal) / binWidth);
            if (idx >= binCount) idx = binCount - 1;
            if (idx < 0) idx = 0;
            incCounts[idx]++;
        }

        double nBase = baselineValues.Count;
        double nInc = incomingValues.Count;

        var pSmoothed = new double[binCount];
        var qSmoothed = new double[binCount];
        double pSum = 0;
        double qSum = 0;

        for (int i = 0; i < binCount; i++)
        {
            pSmoothed[i] = Math.Max(baseCounts[i] / nBase, smoothingEpsilon);
            qSmoothed[i] = Math.Max(incCounts[i] / nInc, smoothingEpsilon);
            pSum += pSmoothed[i];
            qSum += qSmoothed[i];
        }

        double totalPsi = 0.0;
        var bins = new List<HistogramBinComparison>(binCount);

        for (int i = 0; i < binCount; i++)
        {
            double p = pSmoothed[i] / pSum;
            double q = qSmoothed[i] / qSum;
            double contrib = (q - p) * Math.Log(q / p);
            totalPsi += contrib;

            double lo = minVal + i * binWidth;
            double hi = i == binCount - 1 ? maxVal : minVal + (i + 1) * binWidth;

            bins.Add(new HistogramBinComparison
            {
                BinIndex = i,
                LowerBound = lo,
                UpperBound = hi,
                Label = $"{FormatCompact(lo)}–{FormatCompact(hi)}",
                BaselineCount = baseCounts[i],
                IncomingCount = incCounts[i],
                BaselinePercentage = baseCounts[i] / nBase * 100.0,
                IncomingPercentage = incCounts[i] / nInc * 100.0,
                PsiContribution = contrib
            });
        }

        return (Math.Max(0.0, totalPsi), bins);
    }

    private static DriftSeverity ClassifyPsi(double psi, AnalysisConfiguration config)
    {
        if (psi >= config.HighPsiThreshold) return DriftSeverity.High;
        if (psi >= config.ModeratePsiThreshold) return DriftSeverity.Moderate;
        return DriftSeverity.Low;
    }

    private static DriftSeverity EvaluateMissingSeverity(double missingDelta, double alertThreshold)
    {
        if (missingDelta >= Math.Max(alertThreshold * 2.5, 15.0)) return DriftSeverity.High;
        if (missingDelta >= alertThreshold) return DriftSeverity.Moderate;
        return DriftSeverity.Low;
    }

    private static DriftSeverity MaxSeverity(DriftSeverity a, DriftSeverity b) => a >= b ? a : b;

    private static List<double> ExtractFiniteDoubles(IReadOnlyList<string?> rawValues)
    {
        var list = new List<double>(rawValues.Count);
        foreach (var raw in rawValues)
        {
            if (ProfilingService.TryParseFiniteDouble(raw, out var d))
            {
                list.Add(d);
            }
        }
        return list;
    }

    private static string BuildNonDistributionalExplanation(ColumnProfile baseline, ColumnProfile incoming, double missingDelta)
    {
        if (baseline.InferredType == InferredDataType.Date && baseline.DateStats is not null && incoming.DateStats is not null)
        {
            return $"Date range moved from [{baseline.DateStats.MinDate:yyyy-MM-dd} to {baseline.DateStats.MaxDate:yyyy-MM-dd}] to [{incoming.DateStats.MinDate:yyyy-MM-dd} to {incoming.DateStats.MaxDate:yyyy-MM-dd}]. Missing delta: {missingDelta:+0.0;-0.0;0.0} pp.";
        }

        if (baseline.InferredType == InferredDataType.Empty)
        {
            return "Column contains no non-null values in baseline or incoming datasets.";
        }

        return $"Column '{baseline.ColumnName}' ({baseline.InferredType}) has {incoming.DistinctCount} distinct values in incoming vs {baseline.DistinctCount} in baseline. Missing delta: {missingDelta:+0.0;-0.0;0.0} pp.";
    }

    private static string FormatCompact(double value)
    {
        double abs = Math.Abs(value);
        if (abs >= 1_000_000) return $"{value / 1_000_000:0.#}M";
        if (abs >= 1_000) return $"{value / 1_000:0.#}k";
        return value.ToString("0.##", CultureInfo.InvariantCulture);
    }
}