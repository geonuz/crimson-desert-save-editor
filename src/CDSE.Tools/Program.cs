using System.CommandLine;
using System.Security.Cryptography;
using System.Text.Json;
using CDSE.Core.Archives;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;
using CDSE.Tools;

var root = new RootCommand("CDSE tools — local files only");
static FileStream CreateOutput(string path)
{
    path = Path.GetFullPath(path);
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    return new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
}

// Match the shipped resources: readable non-ASCII text, indented unless compact; never overwrites.
void WriteJson(string path, System.Text.Json.Nodes.JsonNode node, bool compact = false)
{
    var options = new JsonSerializerOptions { WriteIndented = !compact, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    using var stream = CreateOutput(path);
    stream.Write(System.Text.Encoding.UTF8.GetBytes(node.ToJsonString(options) + "\n"));
}
var inspect = new Command("inspect", "Verify a SAVE and print its block inventory");
var savePath = new Argument<string>("save");
inspect.Arguments.Add(savePath);
inspect.SetAction(result =>
{
    string path = result.GetValue(savePath)!;
    var save = SaveContainer.Check(path);
    var layout = ParcLayout.Parse(save.Blob);
    Console.WriteLine(JsonSerializer.Serialize(new
    {
        save.Version, Bytes = save.Blob.Length, Sha256 = Convert.ToHexString(SHA256.HashData(save.Blob)),
        Blocks = layout.Blocks
    }, new JsonSerializerOptions { WriteIndented = true }));
});
root.Subcommands.Add(inspect);
var extract = new Command("extract", "Extract one exact virtual path from a PAZ group");
var group = new Argument<string>("group");
var virtualPath = new Argument<string>("path");
var output = new Argument<string>("output");
extract.Arguments.Add(group); extract.Arguments.Add(virtualPath); extract.Arguments.Add(output);
extract.SetAction(result =>
{
    var bytes = new GameArchive(result.GetValue(group)!).Extract(result.GetValue(virtualPath)!);
    using var stream = CreateOutput(result.GetValue(output)!);
    stream.Write(bytes);
    Console.WriteLine($"{bytes.Length} bytes; SHA256 {Convert.ToHexString(SHA256.HashData(bytes))}");
});
root.Subcommands.Add(extract);
var texture = new Command("texture", "Convert DDS to PNG or lossless WebP (maximum 256 × 256)");
var inputImage = new Argument<string>("dds");
var outputImage = new Argument<string>("output");
texture.Arguments.Add(inputImage); texture.Arguments.Add(outputImage);
texture.SetAction(result =>
{
    string target = result.GetValue(outputImage)!;
    string extension = Path.GetExtension(target).ToLowerInvariant();
    if (extension is not ".webp" and not ".png") throw new ArgumentException("Output must be .png or .webp");
    var bytes = TextureImage.Convert(File.ReadAllBytes(result.GetValue(inputImage)!), 256, 256, extension == ".webp");
    using var stream = CreateOutput(target);
    stream.Write(bytes);
});
root.Subcommands.Add(texture);
var refresh = new Command("refresh-items", "Sync item data from an installed game and write baseline resource candidates");
var gameFolder = new Argument<string>("game");
var resourceFolder = new Argument<string>("resources");
var refreshOutput = new Argument<string>("output");
refresh.Arguments.Add(gameFolder); refresh.Arguments.Add(resourceFolder); refresh.Arguments.Add(refreshOutput);
refresh.SetAction(result =>
{
    string target = Path.GetFullPath(result.GetValue(refreshOutput)!);
    if (Path.Exists(target)) throw new IOException("The output folder must be new.");
    string cache = Path.Combine(target, "game_data");
    var sync = GameDataSync.Run(result.GetValue(gameFolder)!, result.GetValue(resourceFolder)!, cache);
    foreach (string name in new[] { "data/item_names.json", "data/item_details.json", "data/max_enchant_map.json" }.Concat(ClientMetadata.Translated.Select(c => $"locale/names_{c}.json")))
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllBytes(Path.Combine(cache, name)))!;
        if (name == "data/item_details.json")
            node = new System.Text.Json.Nodes.JsonObject { ["source"] = "Crimson Desert Enhanced installed client (synchronized)", ["items"] = node["items"]!.DeepClone(), ["stats"] = node["stats"]!.DeepClone() };
        WriteJson(Path.Combine(target, "resources", name), node, name == "data/item_details.json");
    }
    Console.WriteLine($"{sync.Items} items ({sync.Added} added, {sync.Changed} changed), {sync.Images} images, {sync.Unresolved} unresolved -> {target}");
});
root.Subcommands.Add(refresh);
var challenges = new Command("catalog-challenges", "Build the challenge catalog from an installed game, reusing reviewed objectives of the previous catalog");
var challengeGame = new Argument<string>("game");
var previousCatalog = new Argument<string>("previous");
var challengeOutput = new Argument<string>("output");
challenges.Arguments.Add(challengeGame); challenges.Arguments.Add(previousCatalog); challenges.Arguments.Add(challengeOutput);
challenges.SetAction(result =>
{
    var previous = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllBytes(result.GetValue(previousCatalog)!))!.AsObject();
    var catalog = ChallengeCatalogBuilder.Build(new ClientSource(new GameFiles(result.GetValue(challengeGame)!)), previous);
    WriteJson(result.GetValue(challengeOutput)!, catalog);
    Console.WriteLine($"{catalog["groups"]!.AsArray().Count} challenge categories, {catalog["missions"]!.AsObject().Count} mission definitions");
});
root.Subcommands.Add(challenges);
var questCatalog = new Command("catalog-quests", "Build the main and faction quest catalog (chapters, faction cards, missions, stages and branches) from an installed game");
var questGame = new Argument<string>("game");
var questOutput = new Argument<string>("output");
questCatalog.Arguments.Add(questGame); questCatalog.Arguments.Add(questOutput);
questCatalog.SetAction(result =>
{
    var catalog = QuestCatalogBuilder.Build(new ClientSource(new GameFiles(result.GetValue(questGame)!)));
    WriteJson(result.GetValue(questOutput)!, catalog, compact: true);
    var quests = catalog["quests"]!.AsObject().Select(p => p.Value!["kind"]!.GetValue<string>()).ToArray();
    Console.WriteLine($"{catalog["chapters"]!.AsArray().Count} chapters, {quests.Count(k => k == "main")} main quests, {quests.Count(k => k == "faction")} faction quests, {catalog["missions"]!.AsObject().Count} missions");
});
root.Subcommands.Add(questCatalog);
var completionCommand = new Command("challenge-completion", "Carry reviewed completion shapes to a new challenge catalog and learn from saves played without an editor: new shapes, shapes that replace series inference, used tags");
var newCatalogPath = new Argument<string>("catalog");
var oldCatalogPath = new Argument<string>("previous-catalog");
var oldCompletionPath = new Argument<string>("previous-completion");
var completionOutput = new Argument<string>("output");
var completedSaves = new Option<string[]>("--save") { Description = "Save in which the challenges to add are completed", AllowMultipleArgumentsPerToken = true };
foreach (var argument in new[] { newCatalogPath, oldCatalogPath, oldCompletionPath, completionOutput }) completionCommand.Arguments.Add(argument);
completionCommand.Options.Add(completedSaves);
completionCommand.SetAction(result =>
{
    System.Text.Json.Nodes.JsonObject Load(Argument<string> a) => System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllBytes(result.GetValue(a)!))!.AsObject();
    var catalog = Load(newCatalogPath); var oldCatalog = Load(oldCatalogPath); var old = Load(oldCompletionPath);
    try
    {
        var (output, total) = ChallengeCompletionBuilder.Build(catalog, oldCatalog, old, result.GetValue(completedSaves) ?? [], Console.WriteLine);
        int count = output["roots"]!.AsArray().Count;
        WriteJson(result.GetValue(completionOutput)!, output);
        Console.WriteLine($"{count} of {total} challenges completable; {total - count} need a completed reference save");
        return 0;
    }
    catch (InvalidDataException error)
    {
        Console.Error.WriteLine(error.Message);
        return 1;
    }
});
root.Subcommands.Add(completionCommand);
var localeNames = new Command("locale-names", "Build the game-name pack of an added language from the Japanese and Russian packs and the game's string tables");
var localeGame = new Argument<string>("game");
var localeResources = new Argument<string>("resources");
var localeCode = new Argument<string>("language") { Description = "fr, de, es or pt" };
var localeName = new Argument<string>("name") { Description = "The language's own name, e.g. Français" };
var localeOutput = new Argument<string>("output");
foreach (var argument in new[] { localeGame, localeResources, localeCode, localeName, localeOutput }) localeNames.Arguments.Add(argument);
localeNames.SetAction(result =>
{
    var (pack, coverage) = LocaleNamesBuilder.Build(new GameFiles(result.GetValue(localeGame)!), result.GetValue(localeResources)!, result.GetValue(localeCode)!, result.GetValue(localeName)!);
    WriteJson(result.GetValue(localeOutput)!, pack);
    foreach (var (section, (total, found)) in coverage) Console.WriteLine($"{section}: {found}/{total}");
});
root.Subcommands.Add(localeNames);
var catalogs = new Command("catalog-knowledge", "Build the knowledge, fishing, skill, character, NPC, map, collection and learn-source catalogs on top of the shipped resources");
var catalogGame = new Argument<string>("game");
var catalogResources = new Argument<string>("resources");
var catalogOutput = new Argument<string>("output");
catalogs.Arguments.Add(catalogGame); catalogs.Arguments.Add(catalogResources); catalogs.Arguments.Add(catalogOutput);
catalogs.SetAction(result =>
{
    string target = Path.GetFullPath(result.GetValue(catalogOutput)!), resources = result.GetValue(catalogResources)!;
    if (Path.Exists(target)) throw new IOException("The output folder must be new.");
    var game = new GameFiles(result.GetValue(catalogGame)!);
    var source = new ClientSource(game);
    // Later builders start from earlier outputs, so the name packs collect every section.
    var outputs = new Dictionary<string, System.Text.Json.Nodes.JsonNode>();
    System.Text.Json.Nodes.JsonNode Load(string name) => outputs.TryGetValue(name, out var built) ? built : System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllBytes(Path.Combine(resources, name)))!;
    foreach (var (name, node) in KnowledgeCatalogBuilder.Build(source.ForCatalog(), Load)) outputs[name] = node;
    foreach (var (name, node) in CharacterCatalogBuilder.Build(source.ForCatalog(), Load)) outputs[name] = node;
    foreach (var (name, node) in MapCatalogBuilder.Build(source.ForCatalog(), Load)) outputs[name] = node;
    foreach (var (name, node) in SkillCatalogBuilder.Build(source.ForCatalog(), Load)) outputs[name] = node;
    outputs["data/dlc_content.json"] = DlcContentBuilder.Build(source.ForCatalog());
    outputs["data/collection_catalog.json"] = CollectionCatalogBuilder.Build(source.ForCatalog());
    outputs["data/learn_sources.json"] = LearnSourceBuilder.Build(source.ForCatalog());
    foreach (var (name, node) in outputs) WriteJson(Path.Combine(target, name), node, name is "data/skills.json" or "data/map_actions.json" or "data/map_catalog.json" or "data/dlc_content.json" or "data/collection_catalog.json" or "data/learn_sources.json");
    Console.WriteLine($"{outputs["data/knowledge_ui.json"]["itemPaths"]!.AsObject().Count} visible knowledge entries, {outputs["data/fishing_catalog.json"]["fish"]!.AsArray().Count} fish, " +
        $"{outputs["data/skills.json"]["skills"]!.AsObject().Count} skill definitions, {outputs["data/character_names.json"].AsObject().Count} characters, {outputs["data/map_catalog.json"]["scenes"]!.AsArray().Count} map scenes -> {target}");
});
root.Subcommands.Add(catalogs);
var learnPaths = new Command("learn-paths", "Count the learn-from record of every learned knowledge in saves played without an editor, one save per player");
var learnOutput = new Argument<string>("output");
var learnSaves = new Argument<string[]>("saves") { Arity = ArgumentArity.OneOrMore };
learnPaths.Arguments.Add(learnOutput); learnPaths.Arguments.Add(learnSaves);
learnPaths.SetAction(result =>
{
    var catalog = LearnPathBuilder.Build(result.GetValue(learnSaves)!, Console.WriteLine);
    WriteJson(result.GetValue(learnOutput)!, catalog, compact: true);
    Console.WriteLine($"{catalog["knowledge"]!.AsObject().Count} knowledge entries");
});
root.Subcommands.Add(learnPaths);
var gear = new Command("catalog-gear", "Build the catalog of dye parts and of the gear companions can wear from an installed game");
var gearGame = new Argument<string>("game");
var gearOutput = new Argument<string>("output");
gear.Arguments.Add(gearGame); gear.Arguments.Add(gearOutput);
gear.SetAction(result =>
{
    var catalog = GearCatalogBuilder.Build(new GameFiles(result.GetValue(gearGame)!));
    WriteJson(result.GetValue(gearOutput)!, catalog, compact: true);
    Console.WriteLine($"{catalog["dye"]!.AsObject().Count} dyeable items, {catalog["mounts"]!.AsObject().Count} companions, {catalog["wearables"]!.AsObject().Count} wearable items");
});
root.Subcommands.Add(gear);
var furniture = new Command("catalog-furniture", "Build the catalog of furniture the housing book lists (groups, placement costs, life stats) from an installed game");
var furnitureGame = new Argument<string>("game");
var furnitureOutput = new Argument<string>("output");
furniture.Arguments.Add(furnitureGame); furniture.Arguments.Add(furnitureOutput);
furniture.SetAction(result =>
{
    var catalog = FurnitureCatalogBuilder.Build(new ClientSource(new GameFiles(result.GetValue(furnitureGame)!)));
    WriteJson(result.GetValue(furnitureOutput)!, catalog, compact: true);
    var rows = catalog["furniture"]!.AsArray();
    Console.WriteLine($"{rows.Count} furniture parts ({rows.Count(r => r!["base"]!.GetValue<bool>())} base, {rows.Count(r => r!["stats"] is null)} without stats) in {catalog["groups"]!.AsArray().Count} groups");
});
root.Subcommands.Add(furniture);
var gems = new Command("catalog-gems", "Rebuild data/socket_gems.json (Abyss Gear categories, effects and knowledge entries) from an installed game");
var gemsGame = new Argument<string>("game");
var gemsResources = new Argument<string>("resources");
var gemsOutput = new Argument<string>("output");
gems.Arguments.Add(gemsGame); gems.Arguments.Add(gemsResources); gems.Arguments.Add(gemsOutput);
gems.SetAction(result =>
{
    var catalog = GearEffectsBuilder.Build(new GameFiles(result.GetValue(gemsGame)!), result.GetValue(gemsResources)!);
    WriteJson(result.GetValue(gemsOutput)!, catalog);
    Console.WriteLine($"{catalog.Count} Abyss Gears, {catalog.Count(g => g!["amount"] is not null)} with an amount, {catalog.Count(g => g!["level"] is not null)} with a level");
});
root.Subcommands.Add(gems);
try
{
    return root.Parse(args).Invoke(new InvocationConfiguration { EnableDefaultExceptionHandler = false });
}
catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or ArgumentException or FormatException)
{
    Console.Error.WriteLine($"CDSE.Tools: {error.Message}");
    return 1;
}
