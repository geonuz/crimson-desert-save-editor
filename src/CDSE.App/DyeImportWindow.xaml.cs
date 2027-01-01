using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;

namespace CDSE.App;

public partial class DyeImportWindow : Window
{
    public sealed record Option(InventoryItem? Item, string Text, string Enchant, Brush[] Swatches);

    public sealed partial class Row(DyeEntry entry, Option[] options, string? problem, Action<Row, Option?> chosen) : ObservableObject
    {
        public DyeEntry Entry { get; } = entry;
        public Option[] Options { get; } = options;
        public string? Problem { get; } = problem;
        public bool Possible => Problem is null;
        [ObservableProperty, NotifyPropertyChangedFor(nameof(Result))] private bool isChecked;
        [ObservableProperty, NotifyPropertyChangedFor(nameof(Result))] private Option? choice;
        partial void OnChoiceChanged(Option? oldValue, Option? newValue) => chosen(this, oldValue);
        public string Name => ItemCatalog.Shared.InternalName(Entry.Item).Length > 0 ? ItemCatalog.Shared.Name(Entry.Item) : $"{Entry.Name} ({Entry.Item})";
        public Brush[] Swatches => DyeText.Swatches(Entry.Parts);
        public ImageSource? Icon => ItemImages.Get(Entry.Item, 64);
        public string Result => Problem is { } problem ? Tr.Text("dye.problem." + problem)
            : !IsChecked ? Tr.Text("dye.result.skip")
            : Choice?.Item is null ? Tr.Text("dye.create") : Tr.Text(Entry.Parts.Length == 0 ? "dye.result.clear" : "dye.result.apply");
    }
    private readonly Row[] rows;
    private readonly MainViewModel model;
    private readonly bool ready;
    public DyeTarget[] Targets => rows.Where(r => r.IsChecked && r.Possible && r.Choice is not null).Select(r => new DyeTarget(r.Entry, r.Choice!.Item, null)).ToArray();

    // own: for an entry, the item that it is a change of.
    public DyeImportWindow(MainViewModel model, IReadOnlyList<DyeEntry> entries, string title = "dye.import", string? prompt = null, IReadOnlyDictionary<DyeEntry, InventoryItem>? own = null)
    {
        this.model = model;
        var owned = model.DyeCandidates().ToLookup(i => i.Key);
        var plan = model.PlanDyes(entries, own);
        var dyes = model.DyesByItem();
        Option[] Options(DyeEntry entry) =>
        [
            .. owned[entry.Item].Select(i => new Option(i, DyeText.Where(i), i.EnchantLevel is ushort level ? $"+{level}" : "",
                DyeText.Swatches(dyes.GetValueOrDefault((i.Number, i.Key)) ?? []))),
            .. ItemRules.CanAdd(entry.Item) ? new[] { new Option(null, Tr.Text("dye.target.new"), "", []) } : []
        ];
        rows = plan.Select(target =>
        {
            var entry = target.Entry;
            string? problem = target.Problem == "cannot_add" && owned.Contains(entry.Item) ? null : target.Problem;
            return new Row(entry, problem is null ? Options(entry) : [], problem, Chosen);
        }).ToArray();
        InitializeComponent();
        (Title, Prompt.Text) = (Tr.Text(title), prompt ?? Tr.Text("dye.import_prompt"));
        Appearance.BindIconColumn(PictureColumn);
        Loaded += (_, _) => (Content as FrameworkElement)?.SetResourceReference(LayoutTransformProperty, "UiTransform");
        // An entry without dye would take the dye off an owned item, so the user picks that one.
        foreach (var (row, target) in rows.Zip(plan).Where(p => p.First.Possible))
        {
            row.Choice = target.Problem is null ? row.Options.First(o => o.Item == target.Item) : Free(row);
            row.IsChecked = target.Problem is null && (row.Entry.Parts.Length > 0 || target.Item is null || own?.ContainsKey(row.Entry) == true);
        }
        Rows.ItemsSource = rows; ready = true;
        Plan();
    }

    private Row? Holder(InventoryItem item, Row except) => rows.FirstOrDefault(r => r != except && r.IsChecked && r.Choice?.Item == item);
    private Option? Free(Row row) => row.Options.FirstOrDefault(o => o.Item is { } item && Holder(item, row) is null) ?? row.Options.FirstOrDefault(o => o.Item is null) ?? row.Choice;

    private bool swapping;
    private void Chosen(Row row, Option? previous)
    {
        if (!ready || swapping) return;
        swapping = true;
        try
        {
            row.IsChecked = row.Possible;
            if (row.Choice?.Item is { } item && Holder(item, row) is { } other)
                other.Choice = other.Options.FirstOrDefault(o => o.Item == previous?.Item && (o.Item is null || Holder(o.Item, other) is null)) ?? Free(other);
        }
        finally { swapping = false; }
        Plan();
    }
    private void Plan()
    {
        var targets = Targets;
        int created = targets.Count(t => t.Item is null);
        var space = model.InventorySpace();
        bool shared = targets.Where(t => t.Item is not null).GroupBy(t => t.Item).Any(g => g.Count() > 1);
        Accept.IsEnabled = targets.Length > 0 && !shared && space.Used + created <= space.Total;
        Summary.Text = Tr.Format("dye.summary", ("count", (targets.Length - created).ToString("N0")), ("added", created.ToString("N0"))) + (created > 0 ? "\n" + MainViewModel.SpaceText(space, created) : "");
    }
    private void Check(Row row)
    {
        swapping = true;
        try { if (row.IsChecked && row.Choice?.Item is { } item && Holder(item, row) is not null) row.Choice = Free(row); }
        finally { swapping = false; }
        Plan();
    }
    private void OnCheck(object sender, RoutedEventArgs e) { if ((sender as FrameworkElement)?.DataContext is Row row) Check(row); }
    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Space || e.OriginalSource is ComboBox || Rows.SelectedItem is not Row { Possible: true } row) return;
        row.IsChecked = !row.IsChecked; Check(row); e.Handled = true;
    }
    private void OnAccept(object sender, RoutedEventArgs e) { if (Accept.IsEnabled) DialogResult = true; }
}
