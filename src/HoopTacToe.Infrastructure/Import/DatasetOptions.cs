namespace HoopTacToe.Infrastructure.Import;

/// <summary>Settings of the historical dataset import (section <c>Dataset</c> in appsettings.json).</summary>
public sealed class DatasetOptions
{
    public const string SectionName = "Dataset";

    /// <summary>Basketball-Reference team code → current franchise (relative paths start at the working directory).</summary>
    public string FranchiseMappingPath { get; set; } = "data/franchise_mapping.csv";

    /// <summary>Basketball-Reference player id → NBA.com person id, written by tools/build_person_map.py.</summary>
    public string PersonMapPath { get; set; } = "data/nba_person_map.csv";

    /// <summary>Headshot URL; <c>{0}</c> is the NBA.com person id.</summary>
    public string PhotoUrlTemplate { get; set; } = "https://cdn.nba.com/headshots/nba/latest/1040x760/{0}.png";

    /// <summary>
    /// Portraits cropped from Wikimedia Commons photos, with attribution, for players without a headshot; written by
    /// tools/crop_portrait_photos.py from the list of tools/build_commons_photos.py.
    /// </summary>
    public string CommonsPhotosPath { get; set; } = "data/commons_portraits.csv";

    /// <summary>Career NBA/BAA regular-season games that make a player well known without an All-Star selection.</summary>
    public int WellKnownMinCareerGames { get; set; } = 500;
}
