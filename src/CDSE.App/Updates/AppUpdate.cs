using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CDSE.App;

public sealed record AppRelease(Version Version, string Notes, string Package, string Sha256, string? NotesFile = null)
{
    /// <summary>The release notes by interface language (release-notes.json); empty when the release has none or it did not download.</summary>
    public IReadOnlyDictionary<string, string> Translated { get; init; } = new Dictionary<string, string>();
    public string NotesIn(string language) => Translated.GetValueOrDefault(language) ?? Notes;
}

public static class AppUpdate
{
    // By repository id, which survives a rename or transfer of the repository. GitHub redirects the old owner/name address
    // (used up to 1.9.0) to this one, as long as no new repository takes the old name.
    private const string LatestRelease = "https://api.github.com/repositories/1429902571/releases/latest";
    private const string Manifest = "release-manifest.json", Executable = "CDSE.exe", Work = ".update", StartedSignal = "CDSE_UPDATE_STARTED";
    // 1.9.0 and earlier were SaveUltimate: their updater fetches SaveUltimate-<version>-windows-x64.zip, which release.yml
    // still publishes with the program named SaveUltimate.exe, and waits for this signal. Keep both while such versions update.
    // A version installed from that package updates to CDSE-*.zip: the old manifest lists SaveUltimate.exe, so it is moved aside.
    public const string LegacyStartedSignal = "SAVEULTIMATE_UPDATE_STARTED";
    public static Version Current { get; } = new(typeof(AppUpdate).Assembly.GetName().Version!.ToString(3));
    // Only a published folder has a manifest; a build output folder must not replace itself.
    public static bool CanInstall => File.Exists(Path.Combine(AppContext.BaseDirectory, Manifest));
    private static readonly HttpClient http = CreateClient();
    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"CDSE/{Current}"); // GitHub rejects requests without one.
        return client;
    }

    public static async Task<AppRelease?> CheckAsync()
    {
        var release = ReadRelease(await http.GetStringAsync(LatestRelease), Current);
        if (release?.NotesFile is not { } notes) return release;
        // Only text to show: without it the English notes of the release page stand.
        try { return release with { Translated = ReadNotes(await http.GetStringAsync(notes)) }; }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException) { return release; }
    }

    public static AppRelease? ReadRelease(string json, Version current)
    {
        static string? Text(JsonElement item, string key) =>
            item.ValueKind == JsonValueKind.Object && item.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString() : null;
        static string? Download(JsonElement asset) =>
            Uri.TryCreate(Text(asset, "browser_download_url"), UriKind.Absolute, out var uri) &&
            uri.Scheme == Uri.UriSchemeHttps && uri.Host.Length > 0 && uri.UserInfo.Length == 0 ? uri.AbsoluteUri : null;

        using var release = JsonDocument.Parse(json);
        var root = release.RootElement;
        var tag = Regex.Match(Text(root, "tag_name") ?? "", @"^v(\d+\.\d+\.\d+)-");
        if (!tag.Success || !Version.TryParse(tag.Groups[1].Value, out var version))
            throw new InvalidDataException("The latest release has an unknown version.");
        if (version <= current) return null;
        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            string? notes = null, package = null, digest = null;
            foreach (var asset in assets.EnumerateArray())
            {
                string? name = Text(asset, "name");
                if (name == "release-notes.json") notes ??= Download(asset);
                if (name == $"CDSE-{version}-windows-x64.zip" && Download(asset) is { } url &&
                    Regex.Match(Text(asset, "digest") ?? "", @"^sha256:([0-9a-f]{64})\z") is { Success: true } hash)
                    (package, digest) = (url, hash.Groups[1].Value);
            }
            if (package is not null && digest is not null)
                return new(version, WithoutSource(Text(root, "body") ?? ""), package, digest, notes);
        }
        throw new InvalidDataException("The latest release has no verifiable package.");
    }

    // release-notes.json: {"en": "...", "ko": "...", ...}, each the CHANGELOG entry in that language.
    public static Dictionary<string, string> ReadNotes(string json)
        => (JsonSerializer.Deserialize<Dictionary<string, string?>>(json) ?? throw new JsonException("No release notes."))
            .Where(p => !string.IsNullOrWhiteSpace(p.Value)).ToDictionary(p => p.Key, p => WithoutSource(p.Value!));

    // The changelog markdown, which ReleaseNotes shows, without the source link the release page ends with.
    private static string WithoutSource(string text) => Regex.Replace(text, @"\s*^Source: \S+\s*\z", "", RegexOptions.Multiline).Trim();

    public static async Task<string> DownloadAsync(AppRelease release, string folder, IProgress<int> progress)
    {
        // A clean-up still running would delete what this puts in the work folder.
        await cleaning;
        string work = Path.Combine(folder, Work), package = Path.Combine(work, "package.zip");
        if (Directory.Exists(work)) Directory.Delete(work, true);
        Directory.CreateDirectory(work);
        using var response = await http.GetAsync(release.Package, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        long total = response.Content.Headers.ContentLength ?? 0, received = 0;
        await using var source = await response.Content.ReadAsStreamAsync();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var stalled = new CancellationTokenSource();
        byte[] buffer = new byte[1 << 20];
        await using (var target = File.Create(package))
            while (true)
            {
                // HttpClient.Timeout stops at the headers; without this a stalled download never ends.
                stalled.CancelAfter(TimeSpan.FromSeconds(60));
                int read = await source.ReadAsync(buffer, stalled.Token);
                if (read == 0) break;
                await target.WriteAsync(buffer.AsMemory(0, read));
                hash.AppendData(buffer, 0, read);
                received += read;
                if (total > 0) progress.Report((int)(received * 100 / total));
            }
        if (Convert.ToHexStringLower(hash.GetHashAndReset()) != release.Sha256) throw new IOException(Tr.Text("ui.update_damaged"));
        return package;
    }

    // Windows lets a running program and its loaded libraries be moved but not overwritten or deleted,
    // so the release's files go aside and the next start removes them. Anything else in the folder is user data.
    // Returns what puts the previous release back.
    public static Action Install(string package, string folder)
    {
        folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        string fresh = Path.Combine(folder, Work, "new"), old = Path.Combine(folder, Work, "old"), failed = Path.Combine(folder, Work, "failed");
        foreach (string leftover in new[] { fresh, old, failed }) if (Directory.Exists(leftover)) Directory.Delete(leftover, true);
        ZipFile.ExtractToDirectory(package, fresh);
        if (!File.Exists(Path.Combine(fresh, Executable)) || !File.Exists(Path.Combine(fresh, Manifest))) throw new IOException(Tr.Text("ui.update_damaged"));
        string[] incoming = Directory.GetFiles(fresh, "*", SearchOption.AllDirectories).Select(p => Path.GetRelativePath(fresh, p)).ToArray();
        // Reading the previous manifest also removes files a newer release no longer ships.
        string[] outgoing = ReleaseFiles(folder).Concat(incoming).Distinct(StringComparer.OrdinalIgnoreCase).Where(p => File.Exists(Path.Combine(folder, p))).ToArray();
        List<string> movedAside = [], placed = [];
        void Undo()
        {
            // Moved rather than deleted: a virus scanner may still hold a file the new version just used. A file that stays held
            // does not stop the others, the program above all, from going back; the first such error is reported once all were tried.
            Exception? first = null;
            void Back(string source, string target)
            {
                for (int attempt = 1; ; attempt++)
                {
                    try { Move(source, target); return; }
                    catch (Exception error) when (error.IsFileError())
                    {
                        if (attempt < 5) { Thread.Sleep(200); continue; }
                        first ??= error; return;
                    }
                }
            }
            foreach (string file in placed) Back(Path.Combine(folder, file), Path.Combine(failed, file));
            foreach (string file in movedAside) Back(Path.Combine(old, file), Path.Combine(folder, file));
            if (first is not null) throw first;
        }
        try
        {
            foreach (string file in outgoing) { Move(Path.Combine(folder, file), Path.Combine(old, file)); movedAside.Add(file); }
            foreach (string file in incoming) { Move(Path.Combine(fresh, file), Path.Combine(folder, file)); placed.Add(file); }
        }
        catch (Exception error) when (error.IsFileError())
        {
            Undo();
            throw;
        }
        return Undo;
    }
    private static void Move(string source, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Move(source, target);
    }
    private static string[] ReleaseFiles(string folder)
    {
        try
        {
            // ReadAllText because Build.ps1 may write a byte order mark, which JsonDocument refuses.
            using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, Manifest)));
            string prefix = Path.EndsInDirectorySeparator(folder) ? folder : folder + Path.DirectorySeparatorChar;
            return manifest.RootElement.GetProperty("files").EnumerateArray().Select(f => f.GetProperty("path").GetString())
                .OfType<string>().Where(p => !Path.IsPathRooted(p))
                .Where(p => Path.GetFullPath(Path.Combine(folder, p)).StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToArray();
        }
        catch (Exception error) when (error.IsFileError() || error is JsonException or KeyNotFoundException or InvalidOperationException) { return []; }
    }

    public static async Task<bool> StartOrRollbackAsync(string folder, Action rollback)
    {
        bool started = false;
        try
        {
            started = await StartNewVersionAsync(folder);
            return started;
        }
        finally
        {
            if (!started) await Task.Run(rollback);
        }
    }

    // True once the new version says its window is up. False lets this version, still running, put itself back.
    public static async Task<bool> StartNewVersionAsync(string folder)
    {
        string name = "CDSE-update-" + Guid.NewGuid().ToString("N");
        using var started = new EventWaitHandle(false, EventResetMode.ManualReset, name);
        // Not Environment.ProcessPath: that would follow the running program into the folder it was moved aside to.
        var program = new ProcessStartInfo(Path.Combine(folder, Executable)) { WorkingDirectory = folder };
        program.Environment[StartedSignal] = name;
        Process process;
        // Windows or a virus scanner can refuse to run a new program.
        try { process = Process.Start(program)!; }
        catch (System.ComponentModel.Win32Exception) { return false; }
        using (process) return await Task.Run(() => WaitForStart(process, started, TimeSpan.FromMinutes(2)));
    }

    public static bool WaitForStart(Process process, WaitHandle started, TimeSpan limit)
    {
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < limit)
        {
            if (started.WaitOne(200)) return true;
            if (process.HasExited) return started.WaitOne(0);
        }
        try { process.Kill(true); process.WaitForExit(); }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        return false;
    }

    // Tells the version that started this one, if any, that it does not need to roll back.
    public static void ReportStarted()
    {
        foreach (string signal in new[] { StartedSignal, LegacyStartedSignal })
            if (Environment.GetEnvironmentVariable(signal) is { } name && EventWaitHandle.TryOpenExisting(name, out var started))
                using (started) started.Set();
    }

    // The previous version may still be exiting and holding its program file. Clean-ups run one after another, and a download
    // waits for them.
    private static Task cleaning = Task.CompletedTask;
    public static Task CleanUpAsync(string folder) => cleaning = CleanUpAfter(cleaning, folder);
    private static async Task CleanUpAfter(Task before, string folder)
    {
        await before;
        string work = Path.Combine(folder, Work);
        for (int attempt = 0; attempt < 20 && Directory.Exists(work); attempt++)
        {
            try { Directory.Delete(work, true); }
            catch (Exception error) when (error.IsFileError()) { await Task.Delay(500); }
        }
    }
}
