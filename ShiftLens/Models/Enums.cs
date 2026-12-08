namespace ShiftLens.Models;

public enum InferredDataType
{
    Numeric,
    Categorical,
    Date,
    Text,
    Empty
}

public enum DriftSeverity
{
    Low,
    Moderate,
    High
}

public enum SchemaChangeStatus
{
    Unchanged,
    Added,
    Removed,
    TypeChanged,
    PossibleRename
}

public enum ColumnChangeStatus
{
    Stable,
    SchemaChanged,
    QualityDegraded,
    Drifted,
    Added,
    Removed
}

public enum AnalysisSourceType
{
    UserUpload,
    DemoDataset
}