namespace ElPrimoInstaller.Utility;

public enum DefaultAppStatus
{
    Unlocked,
    Locked,
    Original
}

public enum GamesLayout
{
    Stacked = 0,
    Tabs
}

public enum AppLanguage
{
    Auto = 0,
    English = 1,
    Spanish = 2
}

internal sealed class SettingsModel
{
    public bool UseSmokeAPI { get; set; } = true;
    public bool BlockProtectedGames { get; set; } = true;
    public bool EnableProxyByDefault { get; set; }
    public bool DarkModeEnabled { get; set; } = true;
    public bool SortByName { get; set; } = true;
    public bool CheckPreReleases { get; set; }
    public DefaultAppStatus DefaultAppStatus { get; set; } = DefaultAppStatus.Unlocked;
    public GamesLayout GamesLayout { get; set; } = GamesLayout.Tabs;
    public AppLanguage Language { get; set; } = AppLanguage.Auto;
}
