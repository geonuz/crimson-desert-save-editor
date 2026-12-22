using System.IO;
using System.Windows;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CDSE.Core.Saves;

namespace CDSE.App;

public abstract partial class StatusRow : ObservableObject
{
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Glyph)), NotifyPropertyChangedFor(nameof(State))] private CheckStatus? status;
    public string State => Tr.Text("ui.doctor_state_" + (Status?.ToString().ToLowerInvariant() ?? "waiting"));
    public string Glyph => Status switch
    {
        CheckStatus.Ok => "status_ok", CheckStatus.Suspect => "status_suspect", CheckStatus.Error => "status_error",
        CheckStatus.NotRun => "status_skip", _ => "status_wait"
    };
}

public sealed partial class CheckRow(string id, string area) : StatusRow
{
    private SaveCheck? result;
    public string Id => id;
    public string Name => Tr.Text("ui.doctor_check_" + id);
    public string Title => $"{area} · {Name}";
    public SaveFix Fix => result?.Fix ?? SaveFix.None;
    public bool CanFix => Fix != SaveFix.None;
    public string FixLabel => Tr.Text("ui.doctor_fix_" + Fix.ToString().ToLowerInvariant());
    public bool IsIssue => Status is CheckStatus.Suspect or CheckStatus.Error;
    public bool Unfixable => Status == CheckStatus.Error && !CanFix;
    public string Problem
    {
        get
        {
            string key = id switch
            {
                "skills" or "knowledge" or "challenges" or "fishing" or "map" or "companions" or "friendship" => "page",
                "game_version" when Status == CheckStatus.Error => "game_version_old",
                "integrity" when !CanFix => "integrity_lost",
                _ => id
            };
            return Tr.Format("ui.doctor_problem_" + key, ("count", (result?.Count ?? 0).ToString("N0")));
        }
    }
    public string Reason => id switch
    {
        "game_version" => "",
        "enchants" or "sockets" or "unknown_items" or "important_items" when result?.Detail.Length > 0 => Tr.Format("ui.doctor_item_keys", ("keys", result.Detail)),
        _ => Tr.Text(result?.Detail ?? "")
    };
    public bool HasReason => Reason.Length > 0;
    [ObservableProperty] private bool selected;
    public event Action? SelectionChanged;
    partial void OnSelectedChanged(bool value) => SelectionChanged?.Invoke();
    public void Show(SaveCheck? check)
    {
        result = check; Status = check?.Status;
        // A suspect value may be deliberate, so only errors start out selected.
        Selected = check is { Status: CheckStatus.Error, Fix: not SaveFix.None };
        foreach (string name in new[] { nameof(CanFix), nameof(FixLabel), nameof(Problem), nameof(Reason), nameof(HasReason) }) OnPropertyChanged(name);
    }
}

public sealed partial class CheckArea : StatusRow
{
    private static readonly Dictionary<string, string> captions = new()
    {
        ["file"] = "ui.doctor_group_file", ["structure"] = "ui.doctor_group_structure", ["items"] = "tab.items",
        ["journal"] = "tab.knowledge_quest", ["map"] = "tab.maps", ["npc"] = "tab.mercenary", ["other"] = "tab.misc"
    };
    public CheckArea(string id, string[] ids)
    {
        Name = Tr.Text(captions[id]);
        Checks = ids.Select(c => new CheckRow(c, Name)).ToArray();
        foreach (var check in Checks) check.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Status)) Update(); };
    }
    public string Name { get; }
    public CheckRow[] Checks { get; }
    public string Details => string.Join("\n", Checks.Select(c => $"{c.Name}: {c.State}"));
    private void Update()
    {
        var states = Checks.Select(c => c.Status).ToArray();
        Status = states.Contains(CheckStatus.Error) ? CheckStatus.Error : states.Contains(CheckStatus.Suspect) ? CheckStatus.Suspect
            : states.Contains(null) ? null : states.Contains(CheckStatus.NotRun) ? CheckStatus.NotRun : CheckStatus.Ok;
        OnPropertyChanged(nameof(Details));
    }
}
public sealed class CountRow : StatusRow
{
    public CountRow(CheckStatus status, int count) { Status = status; Count = count; }
    public int Count { get; }
}

public sealed class SlotRow(SaveSlot slot) : StatusRow
{
    public SaveSlot Slot => slot;
    public string Path => slot.Path;
    public string Name => slot.Name;
    public string SavedAt => slot.SavedAt;
    public string Group => slot.Group;
    public bool Inspected { get; set; }
}

public sealed partial class DoctorView : StatusRow
{
    public CheckArea[] Areas { get; } = SaveCheckup.Plan.Select(a => new CheckArea(a.Area, a.Ids)).ToArray();
    [ObservableProperty] private string scanText = "";
    [ObservableProperty] private string verdict = "";
    [ObservableProperty] private string subtitle = "";
    [ObservableProperty] private string filePath = "";
    [ObservableProperty] private CountRow[] counts = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasIssues))] private CheckRow[] issues = [];
    [ObservableProperty] private bool canRepair;
    [ObservableProperty] private bool hasFixes;
    [ObservableProperty] private bool canRestore;
    public bool HasIssues => Issues.Length > 0;
}

// A damaged slot stops the game even when the player never selects it, so every slot is checked.
public sealed partial class DoctorPage : UserControl
{
    private MainViewModel model => (MainViewModel)DataContext;
    private readonly List<SlotRow> rows = [];
    private Dictionary<string, CheckRow> checks = [];
    private string? backup;
    private int inspection, scan;
    private bool scanning;
    private Task scanned = Task.CompletedTask;
    public DoctorView View { get; private set; } = null!;
    public IReadOnlyDictionary<string, CheckRow> Checks => checks;

    public DoctorPage()
    {
        InitializeComponent();
        Build();
        IsVisibleChanged += async (_, e) =>
        {
            if (e.NewValue is false) { StopScan(); return; }
            await System.Windows.Threading.Dispatcher.Yield();
            if (IsVisible && DataContext is MainViewModel) await Scan();
        };
        Loaded += (_, _) => FollowLanguage(DataContext as MainViewModel);
        Unloaded += (_, _) => { StopScan(); FollowLanguage(null); };
        DataContextChanged += (_, e) =>
        {
            StopScan();
            if (IsLoaded) FollowLanguage(e.NewValue as MainViewModel);
        };
    }

    private MainViewModel? subscribed;
    private void FollowLanguage(MainViewModel? next)
    {
        if (subscribed == next) return;
        subscribed?.LanguageChanged -= OnLanguageChanged;
        subscribed = next;
        next?.LanguageChanged += OnLanguageChanged;
    }

    private void StopScan()
    {
        scan++; inspection++;
        scanning = false;
        scanned = inspected = Task.CompletedTask;
    }

    private void Build()
    {
        View = new();
        checks = View.Areas.SelectMany(a => a.Checks).ToDictionary(c => c.Id);
        foreach (var check in checks.Values) check.SelectionChanged += () => View.CanRepair = checks.Values.Any(c => c.CanFix && c.Selected);
        Root.DataContext = View;
    }
    private void OnLanguageChanged()
    {
        var selected = Slots.SelectedItem;
        Build();
        if (rows.Count == 0) return;
        ShowSlots();
        Slots.SelectedItem = selected;
        if (!scanning) UpdateSummary();
    }

    public Task Scan() => scanned.IsCompleted ? scanned = ScanSlots() : scanned;

    private async Task ScanSlots()
    {
        int run = ++scan;
        scanning = true;
        try
        {
            rows.Clear();
            rows.AddRange(SaveLocations.Find(SettingsStore.Current).Where(s => File.Exists(s.Path)).Select(s => new SlotRow(s)));
            ShowSlots();
            Slots.SelectedItem = rows.FirstOrDefault(r => string.Equals(r.Path, model.LoadedPath, StringComparison.OrdinalIgnoreCase)) ?? rows.FirstOrDefault();
            foreach (var (slot, done) in rows.Select((r, i) => (r, i + 1)).ToArray())
            {
                View.ScanText = Tr.Format("ui.doctor_scanning", ("done", done.ToString("N0")), ("total", rows.Count.ToString("N0")));
                // Selecting a slot already checks it, so this waits instead of checking the file twice.
                if (slot == Slots.SelectedItem) { await inspected; if (run != scan) return; }
                if (!slot.Inspected)
                {
                    var found = await Task.Run(() => SaveCheckup.Run(slot.Path, Ui.GameVersion));
                    if (run != scan) return;
                    if (!slot.Inspected) slot.Status = Worst(found);
                }
            }
            await inspected;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            if (run == scan) View.ScanText = ErrorCodes.Describe(error);
            return;
        }
        finally { if (run == scan) scanning = false; }
        if (run == scan) UpdateSummary();
    }

    private void ShowSlots() => Slots.ItemsSource = Ui.SlotGroups(rows);

    private void UpdateSummary() => View.ScanText = Tr.Format("ui.doctor_summary", ("total", rows.Count.ToString("N0")),
        ("count", rows.Count(r => r.Status is CheckStatus.Error or CheckStatus.Suspect).ToString("N0")));

    private static CheckStatus Worst(IEnumerable<SaveCheck> found) => found.Any(c => c.Status == CheckStatus.Error) ? CheckStatus.Error
        : found.Any(c => c.Status == CheckStatus.Suspect) ? CheckStatus.Suspect : CheckStatus.Ok;

    private Task inspected = Task.CompletedTask;
    private async void OnSlotSelected(object sender, SelectionChangedEventArgs e) =>
        await (inspected = InspectSelection(Slots.SelectedItem as SlotRow));

    private async Task InspectSelection(SlotRow? slot)
    {
        try { await Inspect(slot); }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            if (slot == Slots.SelectedItem && IsVisible) View.Verdict = ErrorCodes.Describe(error);
        }
    }

    public async Task Inspect(SlotRow? slot)
    {
        int run = ++inspection;
        foreach (var check in checks.Values) check.Show(null);
        View.Issues = []; View.Counts = []; View.CanRepair = false; View.HasFixes = false; View.CanRestore = false; backup = null; View.Status = null;
        View.Verdict = Tr.Text(slot is null ? "ui.no_slots" : "ui.doctor_running");
        View.Subtitle = slot is null ? "" : $"{slot.Name} · {slot.SavedAt}"; View.FilePath = slot?.Path ?? "";
        if (slot is null) return;
        var found = await Task.Run(() => SaveCheckup.Run(slot.Path, Ui.GameVersion, report: c => Dispatcher.BeginInvoke(() => { if (run == inspection) checks[c.Id].Show(c); })));
        if (run != inspection) return;
        foreach (var check in found) checks[check.Id].Show(check);
        slot.Inspected = true; slot.Status = Worst(found);
        View.Status = slot.Status;
        int errors = found.Count(c => c.Status == CheckStatus.Error), suspects = found.Count(c => c.Status == CheckStatus.Suspect);
        View.Verdict = errors > 0 ? Tr.Format("ui.doctor_verdict_error", ("count", errors.ToString("N0")))
            : suspects > 0 ? Tr.Format("ui.doctor_verdict_suspect", ("count", suspects.ToString("N0"))) : Tr.Text("ui.doctor_verdict_ok");
        if (found.FirstOrDefault(c => c.Id == "game_version") is { Detail.Length: > 0 } version) View.Subtitle += " · " + Tr.Format("ui.doctor_saved_by", ("version", version.Detail));
        View.Counts = new[] { CheckStatus.Ok, CheckStatus.Suspect, CheckStatus.Error, CheckStatus.NotRun }
            .Select(status => new CountRow(status, View.Areas.Count(a => a.Status == status))).Where(c => c.Count > 0 || c.Status == CheckStatus.Ok).ToArray();
        View.Issues = checks.Values.Where(c => c.IsIssue).OrderByDescending(c => c.Status).ToArray();
        View.HasFixes = checks.Values.Any(c => c.CanFix);
        View.CanRepair = checks.Values.Any(c => c.CanFix && c.Selected);
        if (!scanning) UpdateSummary();
        if (checks.Values.Any(c => c.Unfixable))
        {
            string? good = await Task.Run(() => SaveDocument.LatestGoodBackup(slot.Path));
            if (run != inspection) return;
            backup = good; View.CanRestore = good is not null;
        }
    }

    private async void OnBrowse(object sender, RoutedEventArgs e)
    {
        if (Owner is not { } owner || Ui.PickSave(owner) is not { } file) return;
        var row = rows.FirstOrDefault(r => string.Equals(r.Path, file, StringComparison.OrdinalIgnoreCase));
        if (row is null)
        {
            row = new SlotRow(new SaveSlot(Path.GetFullPath(file), "manual", "Custom", "", Path.GetFileNameWithoutExtension(file), File.GetLastWriteTime(file)));
            rows.Add(row); ShowSlots();
        }
        Slots.SelectedItem = row;
        await inspected;
    }

    private async void OnRescan(object sender, RoutedEventArgs e) => await Scan();
    private Window? Owner => Window.GetWindow(this);

    // Runs while the game runs too, as the editor's own saves do; the action keeps a backup of the save it replaces.
    private async Task<bool> Change(SlotRow slot, string confirm, Func<IEnumerable<(string Source, string Backup)>> action)
    {
        if (model.Busy || !IsEnabled) return false;
        if (ThemedMessageBox.Show(Owner, confirm, Tr.Text("ui.doctor"), MessageBoxButton.YesNo, MessageBoxResult.No) != MessageBoxResult.Yes) return false;
        bool loaded = string.Equals(slot.Path, model.LoadedPath, StringComparison.OrdinalIgnoreCase);
        if (loaded && !await model.ConfirmLeaveAsync()) return false;
        if (model.Busy || !IsEnabled || Slots.SelectedItem != slot) return false;
        StopScan();
        int run = scan;
        IsEnabled = false;
        try
        {
            string warning;
            model.Busy = true;
            try { warning = await Task.Run(() => MainViewModel.MirrorBackups(action())); }
            finally { model.Busy = false; }
            if (loaded) await model.LoadFileAsync(slot.Path);
            if (warning.Length > 0) ThemedMessageBox.Show(Owner, warning.Trim(), Tr.Text("ui.doctor"), MessageBoxButton.OK);
            return true;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            ThemedMessageBox.Show(Owner, ErrorCodes.Describe(error), Tr.Text("ui.doctor"), MessageBoxButton.OK);
            return false;
        }
        finally
        {
            IsEnabled = true;
            if (run == scan && Slots.SelectedItem == slot) await (inspected = InspectSelection(slot));
        }
    }

    private async void OnRepair(object sender, RoutedEventArgs e) => await RepairSelected();

    public async Task RepairSelected()
    {
        if (Slots.SelectedItem is not SlotRow slot) return;
        var chosen = checks.Values.Where(c => c.CanFix && c.Selected).ToArray();
        if (chosen.Length == 0) return;
        var fixes = chosen.Select(c => c.Fix).ToHashSet();
        string list = string.Join("\n", chosen.Select(c => "• " + c.FixLabel));
        if (await Change(slot, Tr.Format("ui.doctor_confirm", ("list", list)), () => SaveDocument.Repair(slot.Path, fixes)))
            ThemedMessageBox.Show(Owner, Tr.Text("ui.doctor_done"), Tr.Text("ui.doctor"), MessageBoxButton.OK);
    }

    private async void OnRestore(object sender, RoutedEventArgs e)
    {
        if (Slots.SelectedItem is not SlotRow slot || backup is not { } chosen) return;
        string date = File.GetLastWriteTime(chosen).ToString("yyyy-MM-dd HH:mm");
        if (await Change(slot, Tr.Format("ui.doctor_restore_prompt", ("date", date)), () => SaveDocument.RestoreBackup(slot.Path, chosen) is { } made ? [(slot.Path, made)] : []))
            ThemedMessageBox.Show(Owner, Tr.Text("ui.doctor_restore_done"), Tr.Text("ui.doctor"), MessageBoxButton.OK);
    }
}
