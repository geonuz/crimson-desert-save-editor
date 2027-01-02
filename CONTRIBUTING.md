# Development

Use Windows x64, Git, the .NET SDK 10.0.402 (or a later 10.0.4xx patch, see
`global.json`). No C++ compiler or Python is needed.

```text
src/
  CDSE.App/             WPF application (pages, view models, themes)
  CDSE.Core/            Save container, records, edits, edit history, backups, game-data sync
  CDSE.Tools/           Command-line helpers and the builders of the baseline catalogs (not shipped)
resources/              Baseline catalogs, UI translations, fonts and original artwork
tests/                  MSTest suite that needs no saves
scripts/                Build script
```

The application loads `resources/` from beside the EXE. In-app synchronization
writes local updates and images to `game_data/`, which takes precedence over the
baseline data and is never committed.

## Build

From the repository root:

```powershell
./scripts/Build.ps1 -Test
```

The script restores packages in locked mode, builds the solution and runs the
tests.

Keep `packages.lock.json` files in sync with
`Directory.Packages.props`; restore with `--force-evaluate` after changing a package.

The shaders of the Dressing Room are not public (see [LICENSES.md](LICENSES.md)). Without them everything
builds and runs except that page (`PreviewDevice.HasShaders` is false), and the tests that paint report
Inconclusive. With them in `shaders/`, which Git ignores, or in the folder named by `-p:ShaderDirectory=`, the
build of `CDSE.App` compiles them into the program. Never commit shader files here.

Warnings fail the build. `.editorconfig` lists the analyzer rules raised to warnings (unused code, slow patterns,
culture-dependent text); fix a finding rather than suppressing it. Patterns known at compile time use
`[GeneratedRegex]` with a name that says what they match, and case-insensitive ones add
`RegexOptions.CultureInvariant`. `.gitattributes` checks text files out with CRLF.

Write a comment only for what the code cannot say: a mistake that would corrupt a save, a constraint from the game,
Windows or WPF, a byte layout, a license notice, or a known limit (`shortcut:`). Give a number a named constant and a
rule a named method instead, and keep survey evidence (sample counts, dates) out of the source.

## Changes and tests

Reuse the existing edit, validation, relocation and edit history paths in
`SaveDocument`. Every edit builds candidate bytes and goes through `Transact`,
which validates them against the save layout before replacing the document. Add
a focused test for changes to save data or nontrivial behavior.

```powershell
dotnet test tests/CDSE.Tests -c Release
```

These tests need no saves. Each carries a `TestCategory`:

| Category | What it checks | Needs |
|---|---|---|
| `Unit` | Parsers, formats, catalogs, settings, error codes | Nothing |
| `UI` | Windows and dialogs that open without a save | Nothing |
| `Game` | The shipped catalogs against the installed game | The installed game: found in the Steam libraries, or named by `CDSE_GAME` |

Only tests that open a window are `UI`. `Game` tests find the game the way the editor does (its Steam library folders),
so `CDSE_GAME` is needed only for a copy elsewhere; without the game they report Inconclusive. UI tests start the app with
`TestUi.EnsureApp`, which mirrors the resources in `App.xaml`, and never open a real dialog. A test that opens the main
window does it with `using var ui = new UiSession(document)`, which takes the document's edits back and closes the window
even when an assert fails. `TestRun` closes a dialog that opens and fails the run with its title; a Windows file dialog it
cannot close, so the run stops at the 5-minute limit in `test.runsettings`. Use `TempFolder` for temporary files,
`SettingsScope` when a test changes the settings or the theme, and `SyntheticSave` for a small save that `SaveDocument`
opens and edits without a real one. The whole suite should stay under 3 minutes.

A test has one subject and sits in the file named after it; `BoundaryTests` is for damaged or crafted files. Check a rule
(every quest is in one chapter, every theme has the same colors), not how many there are today: a count changes with the
game without anything being wrong. When something is removed, remove its checks too instead of checking that it is gone.

Edits are also tested on real saves. Saves are personal data, so those tests and the saves stay outside the repository.

Test classes run side by side. A test that uses WPF or a process-wide static such as `DlcContent.Hidden` must carry
`[DoNotParallelize]`.

Keep saves, extracted game files, settings, backups, credentials and research
outputs out of the repository. Private notes and measurement evidence are kept
outside it.

Preserve existing copyright notices. Original contributions use MIT; changes to
inherited files retain their existing terms, as listed in [LICENSES.md](LICENSES.md).

## Releases

```powershell
./scripts/Build.ps1 -Test -Publish
./scripts/Build.ps1 -Publish -OutputDirectory releases/CDSE-x.y.z
./scripts/Build.ps1 -Publish -NoOnlineUpdate   # Nexus Mods package
```

`-Publish` creates a self-contained `CDSE.exe` (no .NET installation
needed, precompiled with ReadyToRun) with its native `.dll` files beside it in
`releases/CDSE-<timestamp>/` unless `-OutputDirectory` is given. The
folder also contains `resources/`, `licenses/` (the notices in this repository's
`licenses/` plus those of .NET and the NuGet packages), `LICENSE`, `LICENSES.md`,
`README.md`, `CHANGELOG.md`, `dependencies.lock.json` and a
`release-manifest.json` with the SHA-256 of every file. ZIP that folder for
distribution. Builds are unsigned unless you sign them afterwards; record the
final hashes again after signing.

A change that users notice adds its lines under `## [Unreleased]` at the top of
`CHANGELOG.md` and of `changelog/<code>.md` for every other interface language, and
leaves `Version` alone. Each line in `CHANGELOG.md` is one unwrapped line that ends with the
numbers of its pull requests, such as `(#4)` or `(#4, #7)`: GitHub links them in the release notes. The
translations carry no numbers, and the editor shows none. To release, one last change sets `Version` (and the verified
`GameVersion`) in `Directory.Build.props`, which the window shows under Settings, and
renames those headings to `## [x.y.z]`. Run `dotnet restore CDSE.slnx --force-evaluate`
after it, since the lock file of the tests names the version. An entry lists what users notice, briefly,
under `### New`, `### Fixed` and `### Other` in that order; a fix to something new
in the same release is not listed. The release workflow refuses a version that a
language lacks, and uploads the entries as `release-notes.json`, from which the
updater shows the notes in the editor's language. The update window formats
headings, `- ` bullets (a wrapped line continues its bullet), `**bold**` and
`` `code` ``; other markdown shows as written, so entries keep to these.

Each change comes as a pull request from its own branch off the latest `main`.
`.github/workflows/release.yml` builds and tests it without releasing, unless only documents changed, and for a
raised version also checks that every language has the entry and every line its number.
A push to `main` runs the same workflow. When the version in
`Directory.Build.props` is already released, it only builds and runs the tests that need
no installed game. Otherwise it tests, builds and
publishes a GitHub release tagged `v<version>-<commit>` with two packages:
`CDSE-<version>-windows-x64.zip` (updates itself from GitHub) and
`CDSE-<version>-windows-x64_manual-update.zip` (no online updates; named
`CDSE-<version>-windows-x64-noupdate.zip` up to 1.12.0, renamed in 1.12.1 so GitHub,
which sorts assets by name, lists the standard package first).
The workflow also fetches the private shaders at a pinned commit with the read-only key `SHADERS_DEPLOY_KEY`; when they
change, pin the new commit in the same push.
Keep the tag and the standard package name stable. The updater checks the package name and hash
and offers only higher versions. CDSE 1.10.0 and later use the repository ID.
Starting with 1.12.0, users of SaveUltimate 1.9.0 or earlier must install CDSE
manually once. Keep the old repository name available for GitHub redirects.

House, dye and shop files
share the `.cdse` extension; their `format` field (`CDSE.House`, `CDSE.Dye`, `CDSE.Shop`, see `CdseFiles`)
says what a file holds. The version is also part of the
game-data check, so each new version syncs once at its first start. A push that changes
only documents (`*.md`), `.github/assets/`, `.gitignore` or `tests/` makes no release
(`paths-ignore` in the workflow); the next release carries it, and a run started by hand
(`workflow_dispatch`) still releases, even a version that is already out.

### Online updates

All update code (check, download, install, the Update button and the **Check for
Updates** menu item) and the links to this repository (`GitHub.cs`) live in
`src/CDSE.App/Updates/`. The rest of the app
calls it only through partial methods (`App.StartUpdates`,
`MainWindow.AddUpdateControls`, `MainWindow.LabelUpdateButton`, `AboutWindow.AddStarCard`), which the compiler
drops when their implementation is missing. The `OnlineUpdate` property in
`Directory.Build.props` (default `true`) decides whether that folder and
`AppUpdateTests.cs`/`GitHubTests.cs` are compiled; `-NoOnlineUpdate` passes `-p:OnlineUpdate=false`
and then fails the build if the EXE still contains `AppUpdate`, the GitHub API
address or the address of this repository. That package also leaves out `README.md` and `CHANGELOG.md`, which
describe the GitHub release and updater; the Nexus Mods page and its Changelogs
tab take their place. Keep new update code inside `Updates/` and reach it through a partial
method, so the Nexus Mods build stays free of network code.
