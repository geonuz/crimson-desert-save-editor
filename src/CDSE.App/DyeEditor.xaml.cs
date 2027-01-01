using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using CDSE.Core.Catalogs;
using CDSE.Core.Characters;
using CDSE.Core.Saves;

namespace CDSE.App;

// Dyes one item the way a dyer in the game can.
public partial class DyeEditor : UserControl
{
    private const char NoMaterial = 'n';
    public sealed record Option(int Key, string Text);
    public sealed record Material(int Key, string Name, ImageSource? Picture) { public string Glyph => Picture is not null ? "" : Key == 0 ? "none" : "help"; }
    public sealed class Shade(DyeColour? colour)
    {
        public DyeColour? Colour { get; } = colour;
        public bool Usable => Colour is not null;
        public string? Name => Colour is { } c ? $"#{c.R:X2}{c.G:X2}{c.B:X2}" : null;
        public Brush? Fill { get; } = colour is { } c ? Solid(c) : null;
        private static SolidColorBrush Solid(DyeColour c) { var brush = new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B)); brush.Freeze(); return brush; }
    }
    private uint item;
    private int[] parts = [];
    private DyePart[] dyes = [];
    private DyeChoices choices = new(new HashSet<int>(), new Dictionary<int, string>(), false);
    private DyeParts? game;
    private IReadOnlyDictionary<string, ImageSource?> pictures = new Dictionary<string, ImageSource?>();
    private bool updating, dragging;
    private string language = "";
    public event Action<DyePart[]>? Changed;
    private int[] Selected => [.. Parts.SelectedItems.Cast<DyePartRow>().Select(r => r.Index).Order()];

    public DyeEditor()
    {
        InitializeComponent();
        Fill();
    }
    private void Fill()
    {
        updating = true;
        language = Tr.Language;
        int dye = Math.Max(0, Dyes.SelectedIndex);
        Dyes.ItemsSource = DyeText.Regions.Select((g, i) => new Option(i, DyeText.Group(g))).ToArray();
        Dyes.SelectedIndex = dye;
        Materials.Tag = null;
        updating = false;
    }

    public void Show(uint item, IReadOnlyList<DyePart> dyes, DyeChoices choices, DyeParts game, IReadOnlyDictionary<string, ImageSource?> pictures)
    {
        bool other = this.item != item;
        if (language != Tr.Language) Fill();
        (this.item, this.dyes, this.choices, this.game, this.pictures) = (item, [.. dyes], choices, game, pictures);
        parts = GearCatalog.Shared.PartsOf(item);
        Update(other ? [.. parts.Take(1)] : Selected);
    }

    private DyePart? Dye(int part) => Array.Find(dyes, d => d.Part == part);
    // What they have in common. null: nothing, or there are none.
    private T? Common<T>(IEnumerable<int> among, Func<DyePart?, T> value) where T : struct => among.Select(p => value(Dye(p))).Distinct().Take(2).ToArray() is [var one] ? one : null;
    private int[] WithMaterial(int[] among) => [.. among.Where(p => GearCatalog.Shared.MaterialOf(item, p) != NoMaterial)];
    private int[] WithDirt(int[] among) => [.. among.Where(choices.Dirt.Contains)];

    private void Update(int[] selected)
    {
        updating = true;
        var rows = parts.Select(p => new DyePartRow(item, p, Dye(p))).ToArray();
        Parts.ItemsSource = rows;
        foreach (var row in rows.Where(r => selected.Contains(r.Index))) Parts.SelectedItems.Add(row);
        if (Common(selected, d => d is { Colored: true } ? d.Group : 0) is { } group && Array.IndexOf(DyeText.Regions, group) is >= 0 and var dye) Dyes.SelectedIndex = dye;
        FillShades(selected);
        var (material, soiled) = (WithMaterial(selected), WithDirt(selected));
        if (material.Length > 0) FillMaterials(choices.Kinds.GetValueOrDefault(material[0], ""));
        Materials.SelectedItem = Common(material, d => d?.Texture ?? 0) is { } texture ? Materials.Items.Cast<Material>().FirstOrDefault(m => m.Key == texture) : null;
        Ui.Show(material.Length > 0, Materials);
        Ui.Show(material.Length == 0, NoMaterials);
        Repair.Value = soiled.Length > 0 ? Dye(soiled[0]).RepairLevel() : 0;
        Repair.IsEnabled = soiled.Length > 0;
        Level.Text = soiled.Length > 0 ? $"{Repair.Value:N0}" : "–";
        Ui.Show(choices.Emblem || dyes.Any(d => d.HideSymbol), Emblem);
        Emblem.IsChecked = dyes.Any(d => d.HideSymbol);
        ClearColour.IsEnabled = selected.Any(p => Dye(p) is { Colored: true });
        ClearAll.IsEnabled = dyes.Length > 0;
        PickAll.IsEnabled = selected.Length < parts.Length;
        updating = false;
    }
    // Cloth, leather and metal have pictures of their own.
    private void FillMaterials(string kind)
    {
        if (Materials.Tag as string == kind) return;
        Materials.ItemsSource = Enumerable.Range(0, GearCatalog.Textures + 1).Select(t => (Key: t, Path: game?.Pictures.GetValueOrDefault((uint)t)?.GetValueOrDefault(kind)))
            .Where(m => m.Key == 0 || m.Path is not null).Select(m => new Material(m.Key, DyeText.Source(m.Key), m.Path is null ? null : pictures.GetValueOrDefault(m.Path))).ToArray();
        Materials.Tag = kind;
    }
    private void FillShades(int[] selected)
    {
        uint group = DyeText.Regions[Math.Max(0, Dyes.SelectedIndex)];
        if (Shades.Tag is not (uint known, DyeParts source) || known != group || source != game)
        {
            // The greys are one short of a row.
            var all = game?.Colours.GetValueOrDefault(group) ?? [];
            int greys = all.Count % 10;
            Shades.ItemsSource = all.Take(greys).Select(c => new Shade(c)).Concat(Enumerable.Repeat(0, greys == 0 ? 0 : 10 - greys).Select(_ => new Shade(null))).Concat(all.Skip(greys).Select(c => new Shade(c))).ToArray();
            Shades.Tag = game is null ? null : (group, game);
        }
        var colour = Common(selected, d => d is { Colored: true } && d.Group == group ? (true, new DyeColour(d.R, d.G, d.B)) : default);
        Shades.SelectedItem = colour is (true, var shade) ? Shades.Items.Cast<Shade>().FirstOrDefault(s => s.Colour == shade) : null;
    }

    private void Edit(IEnumerable<int> among, Func<DyePart, DyePart> change)
    {
        var next = dyes.Change(among, change);
        if (next.SameAs(dyes)) return;
        dyes = next;
        Update(Selected);
        Changed?.Invoke(dyes);
    }
    private void OnParts(object sender, SelectionChangedEventArgs e) { if (!updating) Update(Selected); }
    private void OnPickAll(object sender, RoutedEventArgs e) => Update(parts);
    private void OnDye(object sender, SelectionChangedEventArgs e)
    {
        if (updating) return;
        updating = true;
        FillShades(Selected);
        updating = false;
    }
    private void OnShade(object sender, SelectionChangedEventArgs e)
    {
        if (updating || Shades.SelectedItem is not Shade { Colour: { } c }) return;
        uint group = DyeText.Regions[Dyes.SelectedIndex];
        Edit(Selected, d => d with { Colored = true, R = c.R, G = c.G, B = c.B, Group = group });
    }
    private void OnClearColour(object sender, RoutedEventArgs e) => Edit(Selected, d => d with { Colored = false, R = 0, G = 0, B = 0, Group = 0 });
    private void OnMaterial(object sender, SelectionChangedEventArgs e) { if (!updating && Materials.SelectedItem is Material material) Edit(WithMaterial(Selected), d => d with { Texture = (ushort)material.Key }); }
    private void OnRepair(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (updating) return;
        Level.Text = $"{Repair.Value:N0}";
        // Following the thumb would be a step to undo for every number on the way.
        if (!dragging) SetRepair();
    }
    private void OnRepairStart(object sender, DragStartedEventArgs e) => dragging = true;
    private void OnRepairEnd(object sender, DragCompletedEventArgs e) { dragging = false; SetRepair(); }
    private void SetRepair() { byte dirt = DyeChanges.Dirt((int)Repair.Value); Edit(WithDirt(Selected).Where(p => Dye(p).RepairLevel() != (int)Repair.Value), d => d with { Grime = dirt }); }
    private void OnEmblem(object sender, RoutedEventArgs e) => Edit(parts, d => d with { HideSymbol = Emblem.IsChecked == true });
    private void OnClearAll(object sender, RoutedEventArgs e) => Edit(parts, d => new(d.Part, false, 0, 0, 0, 0, 0, null, false));
}
