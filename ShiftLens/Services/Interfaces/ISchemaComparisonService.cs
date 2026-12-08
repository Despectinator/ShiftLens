using ShiftLens.Models;

namespace ShiftLens.Services.Interfaces;

public interface ISchemaComparisonService
{
    SchemaComparisonResult CompareSchemas(
        DatasetProfile baseline,
        DatasetProfile incoming,
        bool enableRenameSuggestions);
}