using System.IO;
using System.Numerics;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using CDSE.App;
using CDSE.App.Preview;
using CDSE.Core.Archives;
using CDSE.Core.Catalogs;
using CDSE.Core.Characters;
using CDSE.Core.Saves;
using Vortice.Direct3D11;

namespace CDSE.Tests;

[TestClass]
public sealed class DressingTests
{
    private static Piece Piece(string name, string ending = "") => new(name, $"character/model/{name}.pac", "", 0, name, 0, ending);
    private static Dictionary<string, Piece> Pieces(params Piece[] pieces) => pieces.ToDictionary(p => p.Name);
    private static DyePart Dye(int part, bool coloured = true, ushort texture = 0, byte? grime = null, bool hide = false) => new(part, coloured, 10, 20, 30, 0, texture, grime, hide);

    [TestMethod]
    [TestCategory("Unit")]
    public void ClothesReplaceAndHideWhatIsUnderThem()
    {
        var body = Pieces(Piece("Head"), Piece("Hair"), Piece("Nude"));
        var outfit = Pieces(Piece("Upperbody"), Piece("Foot"));
        var hides = new Dictionary<string, IReadOnlySet<string>> { ["h"] = new HashSet<string> { "Hair", "Helm" } };
        DyePart[] red = [Dye(0)];
        Dictionary<int, (IReadOnlyList<Piece>, IReadOnlyList<DyePart>)> worn = new()
        {
            [WearSlots.Helmet] = ([Piece("Helm", "h")], []), [WearSlots.Armour] = ([Piece("Upperbody")], red),
            [WearSlots.MainHand] = ([Piece("Sword")], []), [WearSlots.OffHand] = ([Piece("Sword")], []),
        };
        var placed = Dressing.Put(body, outfit, worn, hides).ToDictionary(p => p.Place);
        // The helmet hides the hair but not itself; two swords need two places.
        CollectionAssert.AreEquivalent((string[])["Head", "Nude", "Foot", "Upperbody", "Helm", "Sword", "Sword2"], placed.Keys.ToArray());
        Assert.AreEqual((WearSlots.Armour, red), (placed["Upperbody"].Slot, placed["Upperbody"].Dyes));
        Assert.IsNull(placed["Head"].Slot);
        Assert.HasCount(3, Dressing.Put(body, Pieces(), new Dictionary<int, (IReadOnlyList<Piece>, IReadOnlyList<DyePart>)>(), hides));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void WhatIsCarriedHangsOnItsSocket()
    {
        var own = Matrix4x4.CreateTranslation(1, 2, 3);
        var rules = new Dictionary<string, (string?, string?, bool)>
        {
            ["Sword"] = ("LHip", "Belt", false), ["Bow"] = ("Back", null, true), ["Torch"] = ("RHandProp", null, false), ["MainWeapon_Quiver"] = ("Back", null, false), ["Nowhere"] = (null, null, false),
        };
        var sockets = new Dictionary<string, Matrix4x4> { ["Belt"] = own };
        (string, Matrix4x4)? Carried(string place, int slot = WearSlots.MainHand) => Dressing.Carried(new(place, Piece(place), slot, []), rules, sockets);
        Assert.AreEqual(("LHip", own), Carried("Sword"));
        Assert.AreEqual(("LHip", own), Carried("Sword2", WearSlots.OffHand));
        Assert.AreEqual(("Back", Matrix4x4.Identity), Carried("Bow"));
        Assert.AreEqual(("Back", Matrix4x4.Identity), Carried("MainWeapon_Quiver_Arw"));
        foreach (string unseen in (string[])["Torch", "Nowhere", "Unknown", "Sword2"]) Assert.IsNull(Carried(unseen), unseen);
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void WhatLiesOnTopIsDrawnFurtherInFront()
    {
        static Dictionary<string, IReadOnlySet<string>> Presses(params (string On, string Under)[] pairs) => pairs.GroupBy(p => p.On).ToDictionary(g => g.Key, g => (IReadOnlySet<string>)g.Select(p => p.Under).ToHashSet());
        var own = new Dictionary<string, float> { ["Shirt"] = 1, ["Coat"] = 2, ["Cloak"] = 4 };
        string[] all = ["Cloak", "Shirt", "Coat", "Boots"];
        var leads = Dressing.Leads(all, Presses(("Coat", "Shirt"), ("Cloak", "Coat"), ("Cloak", "Shirt"), ("Coat", "Belt")), own);
        Assert.AreEqual((1f, 3f, 7f, 0f), (leads["Shirt"], leads["Coat"], leads["Cloak"], leads["Boots"]));
        Assert.IsTrue(Dressing.Leads(all, Presses(("Coat", "Shirt"), ("Shirt", "Coat")), own).Values.All(l => l == 0));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void DyesChangeOnlyTheirLayer()
    {
        var material = new CharacterMaterial("SkinnedMeshStandard", new Dictionary<string, string> { ["_baseColorTexture"] = "own" }, new Dictionary<string, Vector4> { ["_dyeingGlobalOpacity"] = Vector4.One, ["_dyeingCustomPropertyMaskR"] = new(1, 0, 0, 0) });
        var layers = new DyeLayers([4, null, 6], ["metal", "metal", "cloth"], [true, true, false]);
        var fabrics = new Dictionary<uint, IReadOnlyDictionary<string, string>> { [2] = new Dictionary<string, string> { ["metal"] = "gold.dds" } };
        var dyed = material.Dyed(layers, [Dye(4, texture: 2, grime: 127), Dye(6, coloured: false, texture: 2, grime: 1, hide: true)], fabrics);
        Assert.AreEqual(new Vector4(10, 20, 30, 255), dyed.Values["_tintColorR"]);
        Assert.AreEqual(("gold.dds", "gold_n.dds", "gold_sp.dds"), (dyed.Textures["_detailDiffuseMaskR"], dyed.Textures["_detailNormalMaskR"], dyed.Textures["_detailMaterialMaskR"]));
        Assert.AreEqual((65537f, 1f), (dyed.Values["_dyeingCustomPropertyMaskR"].X, dyed.Values["_dyeingCustomGrimeOpacityMaskR"].X));
        // The dyer offers no cloth of this kind, and that layer cannot get dirty.
        Assert.IsFalse(dyed.Values.Keys.Concat(dyed.Textures.Keys).Any(k => k.EndsWith("MaskG", StringComparison.Ordinal) || k.EndsWith("MaskB", StringComparison.Ordinal)));
        Assert.AreEqual(new Vector4(1, 1, 1, 0), dyed.Values["_dyeingGlobalOpacity"]);
        Assert.HasCount(2, material.Values, "The material itself stays as it is.");

        var plume = (material with { Shader = "SkinnedMeshHair" }).Dyed(layers, [Dye(4, texture: 2)], fabrics);
        Assert.AreEqual((new Vector4(10, 20, 30, 255), 1, false), (plume.Values["_hairDyeingColor"], plume.Textures.Count, plume.Values.ContainsKey("_tintColorR")));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void AColouringMayLeavePartsToTheFirst()
    {
        static string Part(string name, string? texture) => $"""
            <SkinnedMeshMaterialWrapper _subMeshName="{name}"><Material Name="_resourceMaterial" _materialName="SkinnedMeshStandard"><Vector Name="_parameters">
            {(texture is null ? "" : $"""<MaterialParameterTexture _name="_baseColorTexture"><ResourceReferencePath_ITexture _path="{texture}"/></MaterialParameterTexture>""")}</Vector></Material></SkinnedMeshMaterialWrapper>
            """;
        byte[] file = Encoding.UTF8.GetBytes($"""
            <ModelPropertyList><ModelProperty Index="0">{Part("Shaft", "wood.dds")}{Part("Tip", "iron.dds")}</ModelProperty>
            <ModelProperty Index="1">{Part("Shaft", null)}{Part("Tip", "gold.dds")}</ModelProperty></ModelPropertyList>
            """);
        static (string, string) Seen(Dictionary<string, CharacterMaterial> parts) => (parts["shaft"].Textures["_baseColorTexture"], parts["tip"].Textures["_baseColorTexture"]);
        Assert.AreEqual(("wood.dds", "gold.dds"), Seen(CharacterMaterial.Parse(file, 1)));
        Assert.AreEqual(("wood.dds", "iron.dds"), Seen(CharacterMaterial.Parse(file, 7)));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void FurAndLidsReadTheirMaterial()
    {
        static CharacterMaterial Of(params (string Name, float Value)[] values) => new("SkinnedMeshHair", new Dictionary<string, string>(), values.ToDictionary(v => v.Name, v => new Vector4(v.Value, 0, 0, 0)));
        static (bool, float) Hair(CharacterMaterial material) => HairLook.From(material, null, _ => true) is var look ? (look.Fur, look.Thickness) : default;
        Assert.AreEqual((false, 0.25f), Hair(Of(("_hairThickness", 0.25f), ("_hairFlag", 1))));
        Assert.AreEqual((true, 1f), Hair(Of(("_hairThickness", 0.25f), ("_hairFlag", 3))));
        Assert.AreEqual(1f, LidLook.From(Of(), _ => true).Strength);
        Assert.AreEqual((null, 2f), LidLook.From(Of(("_eyeCoverDiffuseParameter", 255)), _ => false) is var lid ? (lid.Shade, lid.Strength) : default);
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void SharedThingsStayWhileSomebodyHoldsThem()
    {
        var shelf = new Shelf();
        int made = 0;
        MemoryStream Make() { made++; return new(); }
        var (first, second) = (new Shelf.Hold(shelf), new Shelf.Hold(shelf));
        var thing = first.Take("a", Make)!;
        Assert.AreSame(thing, first.Take("a", Make));
        Assert.AreSame(thing, second.Take("a", Make));
        Assert.IsNull(second.Take<MemoryStream>("nothing", () => null));
        first.Dispose();
        Assert.AreEqual((1, true, 2), (made, thing.CanRead, shelf.Count));
        second.Dispose(); second.Dispose();
        Assert.AreEqual((false, 0), (thing.CanRead, shelf.Count));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void TheCameraKeepsTheFigureInReach()
    {
        const float height = 1.8f;
        var camera = new FigureCamera { Aspect = 1.4f };
        Vector4 Seen(float y) { var at = Vector4.Transform(new Vector4(0, y, 0, 1), camera.View * camera.Projection); return at / at.W; }
        camera.Look(FigureShot.Whole, height);
        Assert.IsTrue(Seen(0).Y > -1 && Seen(height).Y < 1, "Head and feet are in the picture.");
        camera.Look(FigureShot.Face, height);
        Assert.IsTrue(Seen(0).Y < -1 && Seen(height * 0.93f).Y is > -0.5f and < 0.5f);
        for (int i = 0; i < 100; i++) { camera.Approach(1); camera.Turn(0, 1); camera.Raise(1); }
        Assert.IsTrue(camera.Position.Y > -0.5f && (camera.Position - new Vector3(0, height, 0)).Length() is > 0.3f and < 1);
        for (int i = 0; i < 100; i++) camera.Approach(-1);
        Assert.IsLessThan(12f, camera.Position.Length());
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void TryingOnLeavesTheSaveAlone()
    {
        int[] slots = [WearSlots.Helmet, WearSlots.Armour];
        var model = new MainViewModel();
        FigureRequest Look() => model.FigureOf(model.DressingSlots(slots));
        var start = Look();
        Assert.IsTrue(start.Outfit && start.Worn.Count == 0 && start.LooksLike(Look()));
        model.TryOn(WearSlots.Helmet, new(1, [Dye(0)]));
        var tried = Look();
        Assert.IsTrue(tried.Outfit && tried.Worn.Single().Key == WearSlots.Helmet);
        Assert.IsFalse(tried.LooksLike(start));
        model.TryOn(WearSlots.Helmet, new(1, [Dye(0)]));
        Assert.IsTrue(tried.LooksLike(Look()));
        model.TryOn(WearSlots.Helmet, new(1, [Dye(1)]));
        Assert.IsFalse(tried.LooksLike(Look()), "Another dye is another look.");
        model.DressingCharacter = Playable.Damiane;
        Assert.IsFalse(model.DressingSlots(slots).Any(s => s.Changed), "Everybody has their own clothes.");
        model.DressingCharacter = Playable.Kliff;
        model.TakeOff(model.DressingSlots(slots)[0]);
        Assert.IsTrue(start.LooksLike(Look()));
        model.TakeOffAll(model.DressingSlots(slots));
        Assert.IsFalse(Look().Outfit);
        model.ResetClothes();
        Assert.IsTrue(start.LooksLike(Look()));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void HiddenThingsStayOn()
    {
        int[] slots = [WearSlots.Helmet, WearSlots.Armour];
        var model = new MainViewModel();
        model.TryOn(WearSlots.Helmet, new(1, []));
        model.Hide(WearSlots.Helmet);
        var seen = model.DressingSlots(slots);
        Assert.AreEqual((true, true), (seen[0].Hidden, seen[0].Changed));
        Assert.IsEmpty(model.FigureOf(seen).Worn);
        Assert.AreEqual(1u, model.DressingChanges(seen).Entries.Single().Item, "What goes into the save does not depend on it.");
        model.Hide(WearSlots.Helmet);
        Assert.HasCount(1, model.FigureOf(model.DressingSlots(slots)).Worn);
        model.Hide(WearSlots.Armour);
        model.ResetClothes();
        Assert.IsFalse(model.CanResetClothes || model.DressingSlots(slots).Any(s => s.Hidden || s.Changed));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void ClothesCanGoBackAndForth()
    {
        int[] slots = [WearSlots.Helmet, WearSlots.Armour];
        var model = new MainViewModel();
        string Worn() => string.Join(",", model.DressingSlots(slots).Select(s => s.Now?.Item ?? 0));
        Assert.IsFalse(model.CanUndoClothes || model.CanRedoClothes);
        model.TryOn([(WearSlots.Helmet, new(1, [])), (WearSlots.Armour, new(2, []))]);
        model.TryOn(WearSlots.Helmet, new(3, []));
        model.TryOn(WearSlots.Helmet, model.DressingSlots(slots)[0].Now!);
        model.Hide(WearSlots.Armour);
        model.UndoClothes();
        Assert.AreEqual("1,2", Worn(), "Neither the same again nor hiding is a step.");
        model.UndoClothes();
        Assert.AreEqual("0,0", Worn(), "A set is one step.");
        Assert.IsFalse(model.CanUndoClothes);
        model.RedoClothes();
        model.RedoClothes();
        Assert.AreEqual(("3,2", false), (Worn(), model.CanRedoClothes));
        model.UndoClothes();
        model.TakeOff(model.DressingSlots(slots)[1]);
        Assert.AreEqual(("1,0", false), (Worn(), model.CanRedoClothes), "A new step leaves nothing to come.");
        model.DressingCharacter = Playable.Damiane;
        Assert.IsFalse(model.CanUndoClothes, "Everybody has their own steps.");
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void RepairLevelsAreTheGames()
    {
        Assert.AreEqual(((byte)0, (byte)127), (DyeChanges.Dirt(100), DyeChanges.Dirt(0)));
        for (int level = 0; level <= 100; level++) Assert.AreEqual(level, Dye(0, grime: DyeChanges.Dirt(level)).RepairLevel());
        Assert.AreEqual(0, ((DyePart?)null).RepairLevel());
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void TheSameDyesAreNoChange()
    {
        WornItem own = new(1, [Dye(0), Dye(3)]);
        Assert.IsFalse(new DressingSlot(3, own, new(1, [Dye(3), Dye(0)]), false).Changed);
        Assert.IsTrue(new DressingSlot(3, own, new(1, [Dye(0)]), false).Changed);
        Assert.IsTrue(new DressingSlot(3, own, null, false).Changed);
        Assert.IsTrue(new DressingSlot(3, null, own, false).Changed);

        DyePart[] red = ((DyePart[])[]).Change([2, 0], d => d with { Colored = true, R = 9 });
        CollectionAssert.AreEqual((int[])[0, 2], red.Select(d => d.Part).ToArray());
        var hidden = red.Change([0, 1, 2], d => d with { HideSymbol = true });
        Assert.HasCount(3, hidden);
        Assert.IsTrue(hidden.Change([5], d => d with { Texture = 4 }).All(d => d.HideSymbol), "The emblem is one thing for all parts.");
        Assert.IsTrue(red.SameAs(hidden.Change([0, 1, 2], d => d with { HideSymbol = false })));
        Assert.IsEmpty(red.Change([0, 2], d => d with { Colored = false, R = 0 }));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void PiecesWithOneNameAreASet()
    {
        static string Sets(params (int, uint, string)[] items) => string.Join(" | ", ArmourSets.Of(items).Select(s => string.Join(",", s.Select(p => p.Item))));
        Assert.AreEqual("1,2,3", Sets((3, 1, "Wolf_Plate_Helm"), (4, 2, "Wolf_Leather_Armor"), (16, 3, "wolf_Fabric_Cloak"), (5, 4, "Bear_Plate_Gloves")));
        // Another number is another version, and one name in two materials is two sets.
        Assert.AreEqual("1,2 | 3,4", Sets((3, 1, "Wolf_Helm_II"), (4, 2, "Wolf_Armor_II"), (3, 3, "Wolf_Helm"), (4, 4, "Wolf_Armor")));
        Assert.AreEqual("1,3 | 2,4", Sets((3, 1, "Wolf_PlateArmor_Helm"), (3, 2, "Wolf_Leather_Helm"), (4, 3, "Wolf_PlateArmor_Armor"), (4, 4, "Wolf_Leather_Armor")));
        Assert.AreEqual("", Sets((3, 1, "Wolf_Helm"), (4, 2, "Sword")));
    }

    [STATestMethod]
    [TestCategory("UI")]
    [DoNotParallelize]
    public void DyeingWorksOnTheChosenParts()
    {
        using var ui = new UiSession();
        uint item = GearCatalog.Shared.Dye.First(d => d.Value.StartsWith("cl", StringComparison.Ordinal)).Key;
        DyePart[] dyes = [];
        int changes = 0;
        var editor = new DyeEditor();
        editor.Changed += d => { dyes = d; changes++; };
        using var temp = new TempFolder();
        var game = GearModelTests.Dyer(temp.Root);
        var kinds = Enumerable.Range(0, 12).ToDictionary(p => p, _ => "metal");
        T Part<T>(string name) => (T)editor.FindName(name);
        void Press(string name) => Part<Button>(name).RaiseEvent(new(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        editor.Show(item, [], new(new HashSet<int> { 1 }, kinds, false), game, new Dictionary<string, System.Windows.Media.ImageSource?>());
        var repair = Part<Slider>("Repair");
        Assert.IsTrue(!repair.IsEnabled && !Part<Button>("ClearAll").IsEnabled && Part<CheckBox>("Emblem").Visibility == Visibility.Collapsed);
        var shades = Part<ListBox>("Shades");
        Part<ComboBox>("Dyes").SelectedIndex = Array.IndexOf(DyeText.Regions, GearModelTests.DyerGroup);
        Assert.AreEqual(110, shades.Items.Count);
        shades.SelectedIndex = 10;
        Assert.AreEqual(new DyePart(0, true, 9, 1, 2, dyes.Single().Group, 0, null, false), dyes.Single());
        Press("PickAll");
        Assert.IsNull(shades.SelectedItem, "The parts differ.");
        // What the game offers for metal, after the item's own.
        var materials = Part<ListBox>("Materials");
        Assert.AreEqual(2, materials.Items.Count);
        materials.SelectedIndex = 1;
        repair.Value = 60;
        Assert.IsTrue(dyes.Length > 1 && dyes.Where(d => GearCatalog.Shared.MaterialOf(item, d.Part) != 'n').All(d => d.Texture == GearModelTests.DyerMaterial));
        Assert.AreEqual((1, 60), (dyes.Single(d => d.Grime is not null).Part, dyes.Single(d => d.Grime is not null).RepairLevel()));
        int before = changes;
        editor.Show(item, dyes, new(new HashSet<int> { 1 }, kinds, true), game, new Dictionary<string, System.Windows.Media.ImageSource?>());
        Assert.AreEqual(before, changes, "Showing is not changing.");
        Press("ClearAll");
        Assert.IsEmpty(dyes);
    }

    [STATestMethod]
    [TestCategory("UI")]
    [DoNotParallelize]
    public void TheDressingRoomSaysWhatItNeeds()
    {
        using var ui = new UiSession();
        var tabs = (TabControl)ui.Window.FindName("CharacterTabs");
        Assert.AreEqual(PreviewDevice.HasShaders ? 4 : 3, tabs.Items.Count, "A build without the shaders has no such page.");
        Assert.AreEqual(PreviewDevice.HasShaders, AppPages.All.Any(p => p.Page == AppPage.DressingRoom));
        if (!PreviewDevice.HasShaders) return;
        ui.Model.CurrentPage = AppPage.DressingRoom;
        ui.Window.UpdateLayout();
        var page = (DressingRoomPage)ui.Window.FindName("DressingRoomArea");
        Assert.AreEqual((Visibility.Visible, Tr.Text("dressing.no_game")), (page.Visibility, ((PageHeader)page.FindName("Header")).Notice.Text));
        foreach (string button in (string[])["Off", "Reset", "OffAll", "ResetAll", "Undo", "Redo", "Sets", "PutIn"]) Assert.IsFalse(((Button)page.FindName(button)).IsEnabled, button);
        Assert.IsEmpty(TestUi.Find<FigureView>(page).ToArray());
        // Too low for two strips, the tools go into one.
        var (frame, tools) = ((FrameworkElement)page.FindName("Frame"), (UIElement)page.FindName("Tools"));
        foreach (var (height, row) in ((double, int)[])[(300, 1), (500, 0)])
        {
            frame.Height = height;
            ui.Window.UpdateLayout();
            Assert.AreEqual(row, Grid.GetRow(tools));
        }
        ((ComboBox)page.FindName("Characters")).SelectedIndex = 2;
        Assert.AreEqual(Playable.Damiane, ui.Model.DressingCharacter);
    }

    [TestMethod]
    [TestCategory("Game")]
    public void OnlyProperEquipmentIsOffered()
    {
        var game = new GameFiles(SyncTests.InstalledGame());
        var equipment = ClientTables.ItemGroups(game.Tables("itemgroupinfo")).Values.Where(g => g.Internal == "ItemGroup_Equip").SelectMany(g => g.Items).ToHashSet();
        var slots = new WearSlots(game);
        foreach (var character in MainViewModel.DressingCharacters)
        {
            uint[] offered = [.. slots.Of(character).SelectMany(s => slots.Items(character, s)).Distinct()];
            Assert.IsNotEmpty(offered, character.ToString());
            Assert.AreEqual("", string.Join(", ", offered.Where(k => !equipment.Contains(k)).Order()), $"{character} is offered items outside the game's equipment group.");
        }
    }

    [TestMethod]
    [TestCategory("Game")]
    public unsafe void FiguresOfTheInstalledGameDraw()
    {
        const uint width = 120, height = 160;
        using var gpu = FacePaintTests.Software();
        var wardrobe = new Wardrobe(SyncTests.InstalledGame());
        using var maker = new FigureMaker(gpu);
        using var stage = new FigureStage(gpu) { Background = new(0, 0, 0, 1) };
        using var picture = gpu.Device.CreateTexture2D(new Texture2DDescription(Vortice.DXGI.Format.R8G8B8A8_UNorm, width, height, 1, 1, BindFlags.RenderTarget));
        using var copy = gpu.Device.CreateTexture2D(picture.Description with { Usage = ResourceUsage.Staging, BindFlags = BindFlags.None, CPUAccessFlags = CpuAccessFlags.Read });
        foreach (uint character in MainViewModel.DressingCharacters)
        {
            int[] slots = [.. wardrobe.Slots.Of(character)];
            CollectionAssert.AreEquivalent(WearSlots.Shown.ToArray(), slots);
            var worn = slots.ToDictionary(s => s, s => new WornItem(wardrobe.Slots.Items(character, s).Order().First(i => wardrobe.Shows(character, i)), []));
            foreach (var request in (FigureRequest[])[new(character, null, new Dictionary<int, WornItem>(), true), new(character, null, worn, false)])
            {
                using var figure = maker.Make(wardrobe, request);
                Assert.IsTrue(figure.Height is > 1.5f and < 2.3f, $"{character}: {figure.Height}");
                stage.Camera.Aspect = (float)width / height;
                stage.Camera.Look(FigureShot.Whole, figure.Height);
                int seen = 0;
                lock (gpu.Context)
                {
                    stage.Draw(figure, picture, 0);
                    gpu.Context.CopyResource(copy, picture);
                    var data = gpu.Context.Map(copy, 0, MapMode.Read);
                    for (int y = 0; y < height; y++)
                        foreach (uint pixel in new ReadOnlySpan<uint>((byte*)data.DataPointer + y * (int)data.RowPitch, (int)width))
                            if ((pixel & 0xFFFFFF) != 0) seen++;
                    gpu.Context.Unmap(copy, 0);
                }
                Assert.IsTrue(seen is > (int)(width * height) / 20 and < (int)(width * height) * 2 / 3, $"{character}: {seen} pixels");
            }
        }
        Assert.AreEqual(0, maker.Shared, "Figures that are gone leave nothing behind.");
    }
}
