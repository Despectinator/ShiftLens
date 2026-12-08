# ShiftLens: project and technical overview

This guide summarizes the project explanation and presentation material supplied with ShiftLens. It is written for readers who want a quick description of the problem, the implementation, and the main limitations.

## What problem does it solve?

Datasets change over time. A newer file might have missing values in more rows, a new category, changed numeric distributions, or added, removed, or retyped columns. Manually checking two large CSV files is slow and can miss subtle changes.

ShiftLens compares an older reference dataset (the baseline) with a newer dataset (the incoming data). It validates both CSVs, builds profiles, compares schemas and column distributions, and reports changes with severity and investigation suggestions.

**Its findings are diagnostic indicators. They do not prove that a business process or machine-learning model has failed, and they do not identify the cause of a change.**

## Example

Imagine comparing two transaction exports. The newer file contains a digital-wallet category, transaction amounts have shifted, and customer-age values are missing more often. ShiftLens highlights those differences so a data team can check whether they were expected or caused by a data pipeline change.

The included synthetic demo compares 750 baseline rows with 820 incoming rows. The presentation highlights example changes such as APAC transaction share moving from 18% to 41% and missing customer age moving from 1.5% to 12.5%.

## Why it is useful

- Compares two files side by side instead of requiring manual inspection.
- Combines schema checks, missingness, and numeric or categorical distribution checks.
- Explains findings in plain language and suggests what to investigate.
- Lets readers move from an overall summary to individual column details.
- Provides configurable sensitivity settings and JSON/CSV exports.
- Runs the comparison locally without a database or external analytics API.

## End-to-end flow

1. **Upload:** select a baseline CSV and an incoming CSV.
2. **Configure:** name the comparison and adjust available thresholds and settings.
3. **Analyse:** the app validates, profiles, compares, and calculates drift findings.
4. **Understand:** review summary metrics, charts, and severity-labelled findings.
5. **Investigate:** open a column to review its detailed comparison.
6. **Share:** export the analysis result as JSON or CSV.

## Technology stack

| Technology | Role in ShiftLens |
| --- | --- |
| C# and .NET 10 | Application and statistical analysis code |
| ASP.NET Core | Web host, app pipeline, service registration, and routing |
| Blazor Web App, Interactive Server | Interactive UI rendered from Razor components with server-side event handling |
| Razor components | Pages and reusable UI elements in `.razor` files |
| CsvHelper | CSV parsing and report writing |
| `System.Text.Json` | JSON report export |
| SVG and CSS | Custom charts and visual styling |
| Small JavaScript helper | Starts browser downloads from a .NET stream |
| xUnit | Tests for drift calculations and CSV edge cases |

## Blazor concepts in the code

| Concept | Where to see it | What it does |
| --- | --- | --- |
| Razor components and `@page` | `Components/Pages/` | Defines the dashboard, new analysis, result, column detail, history, and about pages, each with a route. |
| Router and `RouteView` | `Components/Routes.razor` | Selects the page for a URL and displays a not-found view when no route matches. |
| Layout and `@Body` | `Components/Layout/MainLayout.razor` | Wraps routed pages in the shared navigation and page shell. |
| Parameters and component composition | `Components/Shared/`, `NewAnalysis.razor`, `AnalysisResults.razor` | Passes display values into reusable components and combines them into pages. |
| `@bind` and `@onclick` | Page and shared component files | Connects form/filter values and user actions to C# component state. |
| `EventCallback` | Upload, findings, and comparison components | Lets child components notify their parent when a user selects or inspects something. |
| `EditForm` and validation | `Components/Pages/NewAnalysis.razor`, `Models/AnalysisConfiguration.cs` | Validates comparison settings before running an analysis. |
| `InputFile` | `Components/Shared/FileUpload.razor` | Selects CSV files and reports their validation or processing state. |
| Dependency injection | `Program.cs` and `@inject` directives | Supplies service implementations to pages through interfaces. |
| Interactive Server render mode | `Program.cs` and `Components/App.razor` | Keeps the component logic on the server and sends interactive updates to the browser. |
| JavaScript interop | `wwwroot/js/download.js` and export pages | Uses a small browser helper for file downloads. |

## Analysis services

| Service | Responsibility |
| --- | --- |
| `CsvProcessingService` | Reads and validates CSV structure, duplicate headers, inconsistent rows, and missing-value tokens. |
| `ProfilingService` | Summarizes row/column counts, types, missingness, numeric measures, and category frequencies. |
| `SchemaComparisonService` | Identifies added, removed, retyped, or potentially renamed columns and row-count changes. |
| `DriftDetectionService` | Compares numeric and categorical distributions, missingness, and creates findings. |
| `AnalysisService` | Orchestrates the pipeline, runs the synthetic demo, and retains result history in memory. |
| `SampleDataService` | Generates the demo transaction CSVs. |
| `ReportExportService` | Creates JSON and CSV downloads. |

## Statistical method

Population Stability Index (PSI) is one signal for how much a column distribution has changed. ShiftLens compares proportions in aligned numeric ranges or categories. Smoothing handles zero-frequency bins. The displayed default levels are low below 0.10, moderate from 0.10 to below 0.25, and high at 0.25 or above.

These thresholds are configurable heuristics, not universal standards. Interpretation depends on the data, sample size, and domain. The current engine evaluates columns individually and does not determine causal reasons or prove downstream model performance has degraded.

## Implementation choices

- Custom SVG charts instead of adding a charting package.
- In-memory history instead of a database, which keeps the MVP small but loses history on restart.
- C# services for profiling and drift calculations instead of a separate Python analytics service.
- Blazor and Razor components instead of a separate JavaScript front end.
- One small JavaScript download helper for browser-specific file saving.

## Current limitations

- Each CSV is limited to 25 MB.
- Analysis history is process-wide in-memory state, not per-user storage, and is cleared when the server restarts.
- The app has no sign-in or user isolation; visitors to a shared instance may see the same history. Do not process private data on shared instances.
- Drift results are signals for investigation, not proof of failure or causality.
- The engine currently compares columns individually rather than evaluating multivariate relationships.

## Verification

The repository's current README records the verified local build and test status: `dotnet build ShiftLens.sln` succeeded and all 9 xUnit tests passed during project verification. To repeat those checks on your system, run:

```powershell
dotnet build ShiftLens.sln
dotnet test ShiftLens.sln
```

The supplied Word report contains a verification note from its earlier review of the source ZIP. This overview reflects the current repository status instead.

## Further work described in the report

Possible future additions include persistent storage, authentication and user-specific workspaces, scheduled dataset comparisons, multivariate drift checks, additional configurable statistical methods, and more data sources.
