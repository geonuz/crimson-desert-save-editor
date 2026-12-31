using System.IO;
using System.Numerics;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using CDSE.App;
using CDSE.App.Preview;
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
        FigureRequest Look() => model.LookOf(model.LookSlots(slots));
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
        model.LookCharacter = Playable.Damiane;
        Assert.IsFalse(model.LookSlots(slots).Any(s => s.Changed), "Everybody has their own clothes.");
        model.LookCharacter = Playable.Kliff;
        model.TakeOff(model.LookSlots(slots)[0]);
        Assert.IsTrue(start.LooksLike(Look()));
        model.TakeOffAll(model.LookSlots(slots));
        Assert.IsFalse(Look().Outfit);
        model.ResetLook();
        Assert.IsTrue(start.LooksLike(Look()));
    }

    [STATestMethod]
    [TestCategory("UI")]
    [DoNotParallelize]
    public void TheLookPageSaysWhatItNeeds()
    {
        using var ui = new UiSession();
        var tabs = (TabControl)ui.Window.FindName("CharacterTabs");
        Assert.AreEqual(PreviewDevice.HasShaders ? 4 : 3, tabs.Items.Count, "A build without the shaders has no such page.");
        Assert.AreEqual(PreviewDevice.HasShaders, AppPages.All.Any(p => p.Page == AppPage.Look));
        if (!PreviewDevice.HasShaders) return;
        ui.Model.CurrentPage = AppPage.Look;
        ui.Window.UpdateLayout();
        var page = (LookPage)ui.Window.FindName("LookArea");
        Assert.AreEqual((Visibility.Visible, Tr.Text("look.no_game")), (page.Visibility, ((PageHeader)page.FindName("Header")).Notice.Text));
        foreach (string button in (string[])["Change", "Off", "Reset", "OffAll", "ResetAll"]) Assert.IsFalse(((Button)page.FindName(button)).IsEnabled, button);
        Assert.IsEmpty(TestUi.Find<FigureView>(page).ToArray());
        ((ComboBox)page.FindName("Characters")).SelectedIndex = 2;
        Assert.AreEqual(Playable.Damiane, ui.Model.LookCharacter);
        ui.Model.CurrentPage = AppPage.Dyes;
        ui.Window.UpdateLayout();
        Assert.AreEqual(Visibility.Collapsed, ((Button)((DyePage)ui.Window.FindName("DyeArea")).FindName("ShowLook")).Visibility, "Nothing is selected.");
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
        foreach (uint character in MainViewModel.LookCharacters)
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
