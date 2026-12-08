namespace ShiftLens.Services.Interfaces;

public interface ISampleDataService
{
    Task<(byte[] BaselineCsv, byte[] IncomingCsv)> GenerateDemoDatasetsAsync(CancellationToken cancellationToken = default);
}