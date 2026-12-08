using System.ComponentModel.DataAnnotations;

namespace ShiftLens.Models;

public class AnalysisConfiguration : IValidatableObject
{
    [Required(ErrorMessage = "Please provide a name for this analysis.")]
    [StringLength(80, MinimumLength = 3, ErrorMessage = "Analysis name must be between 3 and 80 characters.")]
    public string AnalysisName { get; set; } = $"Comparison {DateTime.Now:yyyy-MM-dd HH:mm}";

    [StringLength(300, ErrorMessage = "Notes cannot exceed 300 characters.")]
    public string? Notes { get; set; }

    [Range(5, 30, ErrorMessage = "Histogram bin count must be between 5 and 30.")]
    public int HistogramBinCount { get; set; } = 10;

    [Range(0.01, 1.0, ErrorMessage = "Moderate PSI threshold must be between 0.01 and 1.00.")]
    public double ModeratePsiThreshold { get; set; } = 0.10;

    [Range(0.05, 2.0, ErrorMessage = "High PSI threshold must be between 0.05 and 2.00.")]
    public double HighPsiThreshold { get; set; } = 0.25;

    [Range(1.0, 50.0, ErrorMessage = "Missing-value delta alert must be between 1% and 50%.")]
    public double MissingPercentageAlertThreshold { get; set; } = 5.0;

    [Range(5, 25, ErrorMessage = "Maximum chart categories must be between 5 and 25.")]
    public int MaxCategoriesToDisplay { get; set; } = 10;

    public bool EnableRenameSuggestions { get; set; } = true;

    [Range(1e-7, 1e-2, ErrorMessage = "Smoothing epsilon must be between 0.0000001 and 0.01.")]
    public double SmoothingEpsilon { get; set; } = 0.0001;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (HighPsiThreshold <= ModeratePsiThreshold)
        {
            yield return new ValidationResult(
                "High PSI threshold must be greater than the Moderate PSI threshold.",
                new[] { nameof(HighPsiThreshold), nameof(ModeratePsiThreshold) });
        }
    }
}