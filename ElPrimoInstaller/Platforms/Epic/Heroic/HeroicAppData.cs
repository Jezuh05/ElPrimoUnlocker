using Newtonsoft.Json;

namespace ElPrimoInstaller.Platforms.Epic.Heroic;

public class HeroicInstall
{
    [JsonProperty("install_path")] public string InstallPath { get; set; }
}

public class HeroicAppData
{
    [JsonProperty("app_name")] public string AppName { get; set; }

    [JsonProperty("install")] public HeroicInstall Install { get; set; }

    [JsonProperty("namespace")] public string Namespace { get; set; }

    [JsonProperty("title")] public string Title { get; set; }
}