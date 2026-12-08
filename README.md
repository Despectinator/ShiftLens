# ShiftLens

ShiftLens compares an older (baseline) dataset with a newer (incoming) dataset. It checks schema, data quality, and column distributions, then presents changes as findings that a data team can investigate.

## Run it on your computer

### Requirements

- .NET 10 SDK. Install it from the [official .NET 10 downloads page](https://dotnet.microsoft.com/download/dotnet/10.0).
- For Visual Studio, use Visual Studio 2026 version 18.0 or later with the **ASP.NET and web development** workload. Alternatively, use the .NET 10 SDK with Visual Studio Code or another editor.
- Git, to clone this repository.

### Clone and run with Visual Studio

1. Clone this repository:

   ```powershell
   git clone https://github.com/Despectinator/ShiftLens.git
   cd ShiftLens
   ```

2. Open `ShiftLens.sln` in Visual Studio and allow NuGet package restore to finish.
3. Set `ShiftLens` as the startup project if Visual Studio has not selected it already.
4. Run with **Ctrl+F5** (or **F5**). Visual Studio opens the app in your browser.

### Clone and run from a terminal (Windows, macOS, or Linux)

Run these commands from the repository root. The first restore downloads the NuGet dependencies.

```sh
dotnet --info
dotnet restore ShiftLens.sln
dotnet build ShiftLens.sln
dotnet test ShiftLens.sln
dotnet run --project ShiftLens/ShiftLens.csproj --urls http://localhost:5081
```

Then open [http://localhost:5081](http://localhost:5081). Stop the app with **Ctrl+C** in the terminal.

If a command fails, first check that `dotnet --info` lists a .NET 10 SDK. In Visual Studio, also check that the ASP.NET and web development workload is installed.

## Try a comparison

1. Choose **New Comparison**.
2. Upload a baseline CSV and an incoming CSV. Files should be UTF-8 CSVs with a header row; each file can be up to 25 MB.
3. Configure the analysis and run it. You can also choose **Load Demo Dataset** to use synthetic transaction data without preparing files.
4. Review the summary, charts, findings, and column details. Export a report as JSON or CSV.

## Project map

```text
ShiftLens.sln
ShiftLens/
  Components/Pages/            Dashboard, upload, results, history, details, and about pages
  Components/Shared/           Upload, metrics, findings, tables, and SVG charts
  Models/                      Analysis and result models
  Services/                    CSV validation, profiling, schema comparison, drift, and exports
  wwwroot/                     CSS and the small browser download helper
ShiftLens.Tests/               xUnit tests
docs/                           Presentation and project report
```

## Project documents

- [Presentation walkthrough (PPTX)](docs/ShiftLens_Walkthrough.pptx)
- [Presentation and technical report (DOCX)](docs/ShiftLens_Presentation_and_Technical_Report.docx)
- [Technical overview (Markdown)](docs/technical-overview.md)

The Word report is included as supplied and describes the source ZIP it reviewed. For the current setup steps and verification status, use this README.

## Technology

- C#, .NET 10, and ASP.NET Core
- Blazor Web App with Interactive Server rendering
- CsvHelper for CSV processing; `System.Text.Json` for JSON export
- Custom Razor/SVG charts and CSS
- xUnit tests

The solution built successfully and all 9 tests passed during verification.

## Data and privacy note

This is an MVP. Analysis history is held in a server-wide in-memory service, with no sign-in or per-user isolation, and is cleared when the app restarts. A shared deployment can show visitors analyses from other visitors. Use synthetic or non-sensitive CSVs in shared deployments; do not use it for private data without adding authentication and per-user isolation.
