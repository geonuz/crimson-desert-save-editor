using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using CDSE.App;
using CDSE.Core.Saves;

namespace CDSE.Tests;

[TestClass]
public sealed class SettingsTests
{
    [TestMethod]
    [TestCategory("Unit")]
    [DoNotParallelize]
    public void SettingsRoundTripAndSaveDiscoveryPreserveFilesAndMissingRecents()
    {
        using var temp = new TempFolder();
        string root = temp.Root;
        string oldPath = SettingsStore.FilePath; var old = SettingsStore.Current;
        try
        {
            string account = Path.Combine(root, "account/slot100"); Directory.CreateDirectory(account);
            File.WriteAllText(Path.Combine(account, "save.save"), "read-only save");
            File.WriteAllText(Path.Combine(root, "lobby.save"), "excluded");
            Directory.CreateDirectory(Path.Combine(root, "backups")); File.WriteAllText(Path.Combine(root, "backups", "hidden.save"), "excluded");
            var settings = new EditorSettings { Language = "ko", SaveRoot = root, AutoGameFolder = false, RecentSaveFiles = [Path.Combine(root, "missing.save")],
                Theme = "custom", FontScale = 1.25, UiScale = 110, CustomThemeColors = new() { ["bg"] = "#123456" } };
            SettingsStore.FilePath = Path.Combine(root, "config.json"); SettingsStore.Save(settings);
            var read = SettingsStore.Read(SettingsStore.FilePath);
            Assert.AreEqual(settings.FontScale, read.FontScale); Assert.AreEqual("#123456", read.CustomThemeColors["bg"]);
            string malformed = Path.Combine(root, "malformed.json");
            File.WriteAllText(malformed, """{"theme":null,"save_root":null,"recent_save_files":[null,"relative.save"],"custom_theme_colors":null}""");
            var defaults = SettingsStore.Read(malformed);
            Assert.AreEqual("dark", defaults.Theme); Assert.AreEqual("", defaults.SaveRoot); Assert.AreEqual(0, defaults.RecentSaveFiles.Length);
            var rows = SaveLocations.Find(read);
            Assert.IsTrue(rows.Any(r => r.Name == "Save Slot 1"));
            Assert.IsFalse(rows.Any(r => r.FileName is "lobby.save" or "hidden.save"));
            Assert.IsTrue(rows.Any(r => r.Category == "manual" && r.Modified is null));
            Assert.AreEqual("read-only save", File.ReadAllText(Path.Combine(account, "save.save")));
        }
        finally
        {
            SettingsStore.Save(old); SettingsStore.FilePath = oldPath;
        }
    }
}
