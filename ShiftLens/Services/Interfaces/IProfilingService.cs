using ShiftLens.Models;

namespace ShiftLens.Services.Interfaces;

public interface IProfilingService
{
    DatasetProfile ProfileDataset(ParsedDataset dataset);
}