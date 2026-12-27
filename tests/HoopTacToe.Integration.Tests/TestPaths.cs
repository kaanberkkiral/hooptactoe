namespace HoopTacToe.Integration.Tests;

internal static class TestPaths
{
    public static string RepositoryRoot { get; } = FindRepositoryRoot();

    /// <summary>The real dataset downloaded by tools/download_dataset.py (git-ignored).</summary>
    public static string RawDataset { get; } = Path.Combine(RepositoryRoot, "data", "raw");

    public static string FranchiseMapping { get; } = Path.Combine(RepositoryRoot, "data", "franchise_mapping.csv");

    public static string PersonMap { get; } = Path.Combine(RepositoryRoot, "data", "nba_person_map.csv");

    public static string CommonsPhotos { get; } = Path.Combine(RepositoryRoot, "data", "commons_portraits.csv");

    /// <summary>Small hand-written dataset copied next to the test assembly.</summary>
    public static string FixtureDataset { get; } = Path.Combine(AppContext.BaseDirectory, "TestData", "Dataset");

    public static bool RawDatasetAvailable =>
        File.Exists(Path.Combine(RawDataset, "Player Season Info.csv"));

    private static string FindRepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "HoopTacToe.sln")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Repository root (HoopTacToe.sln) not found.");
    }
}

/// <summary>
/// A fact that is skipped when data/raw is missing (run tools/download_dataset.py).
/// CI sets HOOPTACTOE_REQUIRE_DATASET=true, so there a missing dataset fails instead of being skipped.
/// </summary>
public sealed class RequiresDatasetFactAttribute : FactAttribute
{
    public RequiresDatasetFactAttribute() => Skip = DatasetRequirement.SkipReason;
}

/// <summary>Theory version of <see cref="RequiresDatasetFactAttribute"/>.</summary>
public sealed class RequiresDatasetTheoryAttribute : TheoryAttribute
{
    public RequiresDatasetTheoryAttribute() => Skip = DatasetRequirement.SkipReason;
}

internal static class DatasetRequirement
{
    public static string? SkipReason =>
        string.Equals(Environment.GetEnvironmentVariable("HOOPTACTOE_REQUIRE_DATASET"), "true", StringComparison.OrdinalIgnoreCase)
        || TestPaths.RawDatasetAvailable
            ? null
            : "Dataset not found in data/raw; run: python tools/download_dataset.py";
}

/// <summary>
/// A browser (Playwright) test: skipped when no Playwright browser is installed
/// (<c>pwsh tests/HoopTacToe.Integration.Tests/bin/Debug/net10.0/playwright.ps1 install chromium</c>).
/// CI sets HOOPTACTOE_REQUIRE_BROWSER=true, so there a missing browser fails instead of being skipped.
/// </summary>
public sealed class RequiresBrowserFactAttribute : FactAttribute
{
    public RequiresBrowserFactAttribute() => Skip = BrowserRequirement.SkipReason;
}

/// <summary>A browser (Playwright) theory; skipped like <see cref="RequiresBrowserFactAttribute"/>.</summary>
public sealed class RequiresBrowserTheoryAttribute : TheoryAttribute
{
    public RequiresBrowserTheoryAttribute() => Skip = BrowserRequirement.SkipReason;
}

internal static class BrowserRequirement
{
    public static string? SkipReason =>
        string.Equals(Environment.GetEnvironmentVariable("HOOPTACTOE_REQUIRE_BROWSER"), "true", StringComparison.OrdinalIgnoreCase) || BrowserInstalled()
            ? null
            : "No Playwright browser installed; run playwright.ps1 install chromium";

    private static bool BrowserInstalled()
    {
        var root = Environment.GetEnvironmentVariable("PLAYWRIGHT_BROWSERS_PATH") is { Length: > 0 } custom
            ? custom
            : OperatingSystem.IsWindows()
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ms-playwright")
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "ms-playwright");
        return Directory.Exists(root) && Directory.EnumerateDirectories(root, "chromium*").Any();
    }
}
