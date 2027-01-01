using System.IO;
using System.Text.Json.Serialization;
using System.Text.Json;

namespace CDSE.App;

public enum BackupMode { Ask, Always, Never }
public enum StartupAction { Empty, OpenSlots, OpenLastSave }

public sealed record EditorSettings
{
    public string Language { get; init; } = "en";
    public string Theme { get; init; } = "dark";
    public double FontScale { get; init; } = 1;
    public int UiScale { get; init; } = 100;
    public bool CompactMode { get; init; }
    public bool ShowIcons { get; init; } = true;
    public string SaveRoot { get; init; } = "";
    public string AdditionalSaveRoot { get; init; } = "";
    public string GameInstallPath { get; init; } = "";
    public bool AutoGameFolder { get; init; } = true;
    public Dictionary<string, string> CustomThemeColors { get; init; } = [];
    public string[] RecentSaveFiles { get; init; } = [];
    public bool UnlockLimits { get; init; }
    public bool UnlockHousingLimits { get; init; }
    public bool UnlockQuestRecovery { get; init; }
    public bool UnlockWorkerLimit { get; init; }
    public bool UnlockUniqueCompanions { get; init; }
    public bool UnlockResidentLimits { get; init; }
    public bool UnlockBagLimits { get; init; }
    [JsonIgnore] public bool HousingLimitsUnlocked => UnlockLimits && UnlockHousingLimits;
    [JsonIgnore] public bool QuestRecoveryUnlocked => UnlockLimits && UnlockQuestRecovery;
    [JsonIgnore] public bool WorkerLimitUnlocked => UnlockLimits && UnlockWorkerLimit;
    [JsonIgnore] public bool UniqueCompanionsUnlocked => UnlockLimits && UnlockUniqueCompanions;
    [JsonIgnore] public bool ResidentLimitsUnlocked => UnlockLimits && UnlockResidentLimits;
    [JsonIgnore] public bool BagLimitsUnlocked => UnlockLimits && UnlockBagLimits;
    [JsonIgnore] public bool AnyLimitUnlocked => HousingLimitsUnlocked || QuestRecoveryUnlocked || WorkerLimitUnlocked || UniqueCompanionsUnlocked || ResidentLimitsUnlocked || BagLimitsUnlocked;
    public BackupMode BackupBeforeSave { get; init; } = BackupMode.Ask;
    public int BackupRetention { get; init; } = 10;
    public bool MirrorLocalBackups { get; init; } = true;
    public StartupAction Startup { get; init; } = StartupAction.Empty;
    public bool AutoCheckUpdates { get; init; } = true;
    public bool AutoSyncGameData { get; init; } = true;
    /// <summary>A star on GitHub: null never asked for, false left to the browser, true given.</summary>
    public bool? Starred { get; init; }
    public double WindowWidth { get; init; }
    public double WindowHeight { get; init; }
    public bool WindowMaximized { get; init; }
    public bool? NavigationCollapsed { get; init; }
}

public static class SettingsStore
{
    private static readonly JsonSerializerOptions json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) }
    };
    public static string FilePath { get; set; } = Path.Combine(AppContext.BaseDirectory, "editor_config.json");
    public static EditorSettings Current { get; private set; } = Read(FilePath);
    public static EditorSettings Read(string path)
    {
        try
        {
            byte[] bytes = File.ReadAllBytes(path);
            var value = JsonSerializer.Deserialize<EditorSettings>(bytes, json) ?? new();
            // Settings from before Limit Unlock had only the housing switch.
            using var document = JsonDocument.Parse(bytes);
            bool legacy = value.UnlockHousingLimits && document.RootElement.ValueKind == JsonValueKind.Object && !document.RootElement.TryGetProperty("unlock_limits", out _);
            return value with
            {
                UnlockLimits = value.UnlockLimits || legacy,
                Language = value.Language ?? "en",
                Theme = Appearance.NormalizeTheme(value.Theme),
                SaveRoot = value.SaveRoot ?? "", AdditionalSaveRoot = value.AdditionalSaveRoot ?? "", GameInstallPath = value.GameInstallPath ?? "",
                CustomThemeColors = value.CustomThemeColors ?? [],
                RecentSaveFiles = (value.RecentSaveFiles ?? []).Where(p => !string.IsNullOrWhiteSpace(p) && Path.IsPathFullyQualified(p)).ToArray(),
                FontScale = Math.Clamp(value.FontScale, .75, 2),
                UiScale = Math.Clamp(value.UiScale, 75, 200),
                BackupRetention = Math.Max(0, value.BackupRetention),
                WindowWidth = double.IsFinite(value.WindowWidth) ? Math.Max(0, value.WindowWidth) : 0,
                WindowHeight = double.IsFinite(value.WindowHeight) ? Math.Max(0, value.WindowHeight) : 0
            };
        }
        catch (Exception e) when (e.IsFileError() || e is JsonException) { return new(); }
    }
    public static void Save(EditorSettings settings)
    {
        string temp = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(settings, json)); File.Move(temp, FilePath, true); Current = settings; }
        finally
        {
            try { File.Delete(temp); }
            catch (Exception error) when (error.IsFileError()) { }
        }
    }
    public static void Remember(string path) => Save(Current with { RecentSaveFiles = Current.RecentSaveFiles.Prepend(Path.GetFullPath(path)).Distinct(StringComparer.OrdinalIgnoreCase).Take(30).ToArray() });
}
