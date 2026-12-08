namespace ShiftLens.Models;

public sealed class DriftFinding
{
    public required string Id { get; init; }
    public required string ColumnName { get; init; }
    public required string Category { get; init; }
    public required DriftSeverity Severity { get; init; }
    public required string Title { get; init; }
    public required string WhatChanged { get; init; }
    public required string RelevantMetric { get; init; }
    public required string WhyItMatters { get; init; }
    public required string RecommendedInvestigation { get; init; }
}