using System.IO;
using CDSE.Core.Saves;

namespace CDSE.App;

public partial class MainViewModel
{
    public DyedItem[] ReadDyes()
    {
        try { return document?.ReadDyes() ?? []; }
        catch (InvalidDataException error) { Status = ErrorCodes.Describe(error); return []; }
    }
    public Dictionary<(ulong Number, uint Key), DyePart[]> DyesByItem() => ReadDyes().DistinctBy(d => (d.Item.Number, d.Item.Key)).ToDictionary(d => (d.Item.Number, d.Item.Key), d => d.Parts);
    public bool CanDye => document?.CanDye == true;
    public DyeTarget[] PlanDyes(IReadOnlyList<DyeEntry> entries, IReadOnlyDictionary<DyeEntry, InventoryItem>? meant) => document?.PlanDyes(entries, true, meant) ?? [];
    public InventoryItem[] DyeCandidates() => document?.DyeCandidates() ?? [];
    public (decimal Used, int Total) InventorySpace() => document?.BagSpace() ?? default;

    public void ExportDyes(string path, DyeEntry[] entries)
    {
        try { DyeFiles.Write(path, entries); Status = Tr.Format("dye.exported", ("count", entries.Length.ToString("N0")), ("file", Path.GetFileName(path))); }
        catch (Exception error) when (error.IsFileError())
        {
            Status = Tr.Text("Operation failed: ") + ErrorCodes.Describe(error);
            ThemedMessageBox.Show(Status, Tr.Text("dye.title"), System.Windows.MessageBoxButton.OK);
        }
    }

    public void CopyDyeCode(DyeEntry[] entries)
    {
        if (entries.Length == 0) return;
        string code = DyeFiles.ToCode(entries);
        Status = Ui.Copy(code, Tr.Text("dye.title")) ?? Tr.Format("dye.code_copied", ("count", entries.Length.ToString("N0")), ("length", code.Length.ToString("N0")));
    }

    public static DyeEntry[]? ReadDyeCode(string text, out string problem)
    {
        problem = "";
        if (string.IsNullOrWhiteSpace(text)) { problem = Tr.Text("dye.no_code"); return null; }
        try { return DyeFiles.FromCode(text); }
        catch (InvalidDataException error)
        {
            problem = error.Message == "Not a dye code." ? Tr.Text("dye.no_code") : Tr.Text("dye.bad_code");
            return null;
        }
    }

    public static DyeEntry[]? ReadDyeFile(string path, out string problem) => ReadFile(DyeFiles.Read, path, "dye.unreadable", out problem);

    public async Task ApplyDyesAsync(DyeTarget[] targets, string caption = "dye.import")
    {
        if (!CanSave() || targets.Length == 0) return;
        uint[] keys = targets.Select(t => t.Entry.Item).ToArray();
        int created = targets.Count(t => t.Item is null);
        await EditItemsAsync(Tr.Text(caption), () => Caption(caption), () => ItemNames(keys),
            doc => doc.ApplyDyes(targets), Tr.Format("dye.imported", ("count", (targets.Length - created).ToString("N0")), ("added", created.ToString("N0"))));
    }
}
