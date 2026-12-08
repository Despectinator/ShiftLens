using Microsoft.AspNetCore.DataProtection;
using ShiftLens.Components;
using ShiftLens.Services;
using ShiftLens.Services.Interfaces;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddConsole();

if (builder.Environment.IsDevelopment())
{
    builder.Services.AddDataProtection()
        .PersistKeysToFileSystem(new DirectoryInfo(
            Path.Combine(builder.Environment.ContentRootPath, ".dataprotection-keys")));
}

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents(options =>
    {
        options.DetailedErrors = builder.Environment.IsDevelopment();
    });

builder.Services.AddSingleton<ICsvProcessingService, CsvProcessingService>();
builder.Services.AddSingleton<IProfilingService, ProfilingService>();
builder.Services.AddSingleton<ISchemaComparisonService, SchemaComparisonService>();
builder.Services.AddSingleton<IDriftDetectionService, DriftDetectionService>();
builder.Services.AddSingleton<ISampleDataService, SampleDataService>();
builder.Services.AddSingleton<IReportExportService, ReportExportService>();
builder.Services.AddSingleton<IAnalysisService, AnalysisService>();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
