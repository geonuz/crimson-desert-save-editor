<h1 align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset=".github/assets/cdse-horizontal-dark-1200w.png">
    <source media="(prefers-color-scheme: light)" srcset=".github/assets/cdse-horizontal-light-1200w.png">
    <img src=".github/assets/cdse-horizontal-light-1200w.png" alt="CDSE — Crimson Desert Save Editor" width="440">
  </picture>
</h1>

<h3 align="center">Edit your save. Leave no trace.</h3>
<p align="center">Native-faithful save editing for <i>Crimson Desert</i> — every change written the way the game itself would.</p>

<p align="center">
  <a href="#supported-versions">Versions</a> · <a href="#install"><b>Install</b></a> ·
  <a href="#features">Features</a> · <a href="#safety-and-save-doctor">Save Doctor</a> ·
  <a href="#updates">Updates</a> · <a href="#support">Support</a>
</p>

<p align="center">
  <a href="https://github.com/geonuz/crimson-desert-save-editor/releases/latest"><img src="https://img.shields.io/github/v/release/geonuz/crimson-desert-save-editor?label=release&color=C81D4E" alt="Latest Release"></a>
  <a href="https://github.com/geonuz/crimson-desert-save-editor/releases"><img src="https://img.shields.io/github/downloads/geonuz/crimson-desert-save-editor/total?label=downloads&color=E53538" alt="Total Downloads"></a>
  <a href="https://discord.gg/heESrXvMqj"><img src="https://img.shields.io/badge/Discord-Presets%20%26%20Community-5865F2?logo=discord&logoColor=white" alt="Join Discord"></a>
  <img src="https://img.shields.io/badge/platform-Windows%20x64-182129" alt="Windows x64">
  <a href="LICENSE"><img src="https://img.shields.io/github/license/geonuz/crimson-desert-save-editor?color=3A4B5C" alt="License"></a>
</p>

<p align="center"><sub>UI Languages: English · 한국어 · 日本語 · Русский · Français · Deutsch · Español · Português (BR)</sub></p>

**Open source, structure-faithful, and built for safety.** CDSE (called SaveUltimate up to 1.9.0) is an unofficial Windows x64 save editor for *Crimson Desert*, rebuilt in C#/.NET from the original Python/Qt editor. Developed and maintained by geonuz with assistance from AI agents.

<!-- Optional hero screenshot. Uncomment when a screenshot is ready.
<p align="center">
  <img src=".github/assets/app-overview.png" width="900" alt="CDSE main interface">
  <br><sub>Clean, localized editing backed by your own game data.</sub>
</p>
-->

## Supported Versions

| Game version | Status |
| --- | --- |
| **2.07.03** (with or without DLC 1) | Verified with this release (green in **Select save file**) |
| **Earlier 2.x** | Opens and edits, not tested with this release (yellow; asks before opening) |
| **1.x** | Not supported (red; cannot be opened, `[CDSE-301]`) |

> [!NOTE]
> - **Game Data Sync** requires an installed game folder of **2.07.00** or later (2.06.00 changed the layout of every game data table, and 2.07.00 that of characters, which the companion pictures come from).
> - **Dressing Room** reads its 3D models from the same game folder and needs a graphics card with Direct3D 11.
> - **DLC Detection**: Without `dlc/dlc_01` in the game folder, the header says so, and DLC items, knowledge, fish, skills, challenges, and map places are hidden and cannot be edited.
> - **Settings** shows the editor version and the game version it was verified with; **Select save file** shows the game version each save was last saved in.
> - Game names, icons, and descriptions are read directly from your local installation's localization data.

## Install

**[Download CDSE for Windows x64 →](https://github.com/geonuz/crimson-desert-save-editor/releases/latest)**

No separate .NET runtime is required.

1. Download the Windows ZIP from [Releases](https://github.com/geonuz/crimson-desert-save-editor/releases/latest) and extract it to a writable folder.
2. Run **`CDSE.exe`** (keep all shipped `.dll` files and `resources/` beside the executable; it does not run without them).
3. Open **Settings**, select your *Crimson Desert* installation folder, and run **Sync game data**.
4. Click **Open** to load a save, make your edits, and click **Save**.

<details>
<summary><b>Folder layout & local game data sync</b></summary>

Sync reads your installed game **without modifying it**, extracting item data, localized names, and item/fish/skill images locally (no game images are bundled or downloaded). Placeholder icons appear until the first sync.

```text
CDSE.exe
*.dll               Native libraries for images and the interface (shipped)
resources/          Baseline catalogs, translations, and artwork (shipped)
licenses/           Third-party notices (shipped)
editor_config.json  Editor preferences
error.log           Details of reported errors
backups/            Copies of your save backups, by account and slot
game_data/          Synchronized game data and images
.update/            Files of an update in progress, removed at the next start (GitHub package only)
```

</details>

## Features

The editor checks the structure of your save before and after editing. Keep a separate backup, especially before using **Settings → Editing & Limits**. You can enable quest recovery or relax limits for housing, bags, guest workers, unique pets and mounts, the pond and the insect enclosure. Each option requires both the main switch and its own switch. Going beyond the usual limits can affect your game.

| Category | Highlights |
| --- | --- |
| **Items** | Inventory quantities & copies, vendor repurchase swap, collection box, item database with item add |
| **Character** | Equipment enchantments, Abyss Gear sockets with effects, Watch-and-Learn skills, a 3D Dressing Room to try on and dye gear, dye sharing by `.cdse` file & code |
| **Adventure Journal** | Main and faction quests, checkpoint recovery, knowledge entries & levels, challenge completion, fishing records |
| **Map** | Nodes & places, memory fragments, full map reveal, Abyss points, crafting stations, chests & ore deposits |
| **NPC** | Mercenary looks, Grey-0 & festival recruits, trust & DLC bonds |
| **Pets & Mounts** | Pets, horses, special mounts, wagons & ships — add, remove, rename, reorder, change gear |
| **Housing** | 15 housing plots, `.cdse` house export & import, 180° house rotation, DLC shop renown and `.cdse` decoration export & import, furniture catalog with stats & registration, pond fish and insect enclosure add & remove |
| **Other** | Forward game clock adjustment, Save Doctor, edit history, eight themes + custom colors |

<details>
<summary><b>Items</b> — Inventory, Item Swap, Collection, Database</summary>

- **Inventory**: Set the quantity of one or several items (`1`–`999,999,999`) or delete them. An item that does not stack, such as equipment, becomes that many separate copies as long as the bag has room; for one that stacks, the editor shows how many slots the game uses. Items carried by mercenaries are skipped. The Special Items bag, where game 2.06 puts DLC and Drops rewards, has its own filter. Collection documents locked in the quest bag as important items can be released into the inventory, as reading them in the game would.
- **Item Swap (Repurchase)**: Replace an item in a vendor's buy-back list with another item, then buy it back in the game.
- **Collection**: Fill the collection box by item or by class (documents, recipes, books, treasure maps, keys and more) and optionally learn the knowledge each item teaches. Items go in as the game stores them, never as important items; filling again releases ones an earlier version left important.
- **Item Database**: Browse every item with its icon, key, localized name, and how many you own, and add ordinary items to the inventory. Items the game handles in its own way, such as quest items, keys, and papers, cannot be added.

</details>

<details>
<summary><b>Character</b> — Equipment, Sockets, Skills, Dressing Room, Dye Sharing</summary>

- **Equipment**: Set enchantment levels up to each item's game limit, including mercenary gear, with owner filtering.
- **Sockets**: Unlock slots up to the equipment's limit and insert, replace, or remove Abyss Gear. Only gears the game lets that equipment hold are listed, each with what it does: the amount of a stat gear (Attack +2, Move Speed +4%) or the effect of a skill gear.
- **Skills**: Learn Watch-and-Learn skills for Kliff, Oongka, and Damiane — one, several, or all at once — using the record the game writes when you watch them (level investments stay in-game).
- **Dressing Room**: See Kliff, Oongka, or Damiane in 3D with the face, gear, and dyes of your save, lit as on a clear day in the game.
  - **Try on** a whole armor set at once or any single piece they can wear. Undo and redo each step, take pieces off, or hide a slot with its eye.
  - **Dye** each part with the colors and materials the game's dyer offers, set its repair level from 0 to 100, or hide the symbol.
  - **Apply to the save** changes the items you own or makes missing ones in the inventory; nothing touches the save before that. You put them on in the game.
  - Rings, earrings, and bags are not shown, cloth does not move, and light and colors differ a little from the game.
- **Dye Sharing**: See the color, dye, material, and repair level of each dye part of your gear. Export checked items, or the set Kliff, Oongka, or Damiane wears, to a `.cdse` file or as a code to paste in a message (`CDSE-DYE:…`), and import either: owned items are dyed, missing ones are made in the inventory already dyed. This also works in a save in which nothing was ever dyed. No dye is used up.

</details>

<details>
<summary><b>Adventure Journal</b> — Knowledge, Main Quests, Faction Quests, Challenges, Fishing</summary>

- **Knowledge**: Learn/unlearn selected entries, set the level of a learned entry, or apply maximum levels in bulk. Each entry shows how the save recorded it was learned (the game's code and what it means); unlearning clears that record, so learning the entry again records it anew.
- **Main Quests and Faction Quests** show progress by chapter, region and faction. For a stuck quest, select a mission or checkpoint, choose **Reset Progress** or **Complete**, then review the changes. Recovery only edits the journal. Skipping events can leave rewards missing or block later quests, especially if the quest has never started.
- **Challenges**: Complete whole challenges, several at once, or selected checkpoints. The four under Sea Legends are view-only for now, because no save with them completed has been checked yet.
- **Fishing**: Learn fish knowledge and set the size of a recorded catch (requires at least one fish caught in-game).

</details>

<details>
<summary><b>Map</b> — Nodes & Places, Memory Fragments, Environment</summary>

- **Nodes & Places**: Activate whole categories or chosen places (nodes, regions, hidden spaces, caves, spires, shadow sanctums, witch hideouts, Greymane shrines, the Abyss, and each region's bell).
- **Memory Fragments**: Activate one, several, or all at once.
- **Other Environment**: Reveal the full map and activate by group the Abyss Nexus points and Abyss Cressets (completing the challenge paired with each), crafting and utility stations, treasure chests, and 13 kinds of ore and mineral deposits. *(Items, recipes, resources, and rewards themselves are not awarded.)*

</details>

<details>
<summary><b>NPC</b> — Mercenaries, Trust</summary>

- **Mercenaries**: See each mercenary's skills and introduction. Apply Appearance gives a melee or ranged mercenary the look of any helmet, armor, gloves, shoes, or cloak it can wear: an item you have is copied as the game does and stays yours, with the choice of its dye or the default colors when you have dyed one; men wear men's clothes and women women's, and Reset Appearance takes every look off. Add or remove Grey-0 robot workers and festival recruits, even on a save that has none yet. Shop staff are not listed.
- **Trust**: Set trust (`0`–`100` in steps of `5`) and raise DLC bonds toward Kliff, Oongka, or Damiane. After raising Kliff's bond with a witch, talk to her once in the game and her romance quest moves on from the new bond.

</details>

<details>
<summary><b>Pets & Mounts</b> — Pets, Horses, Special Mounts, Blackstar / A.T.A.G., Wagons, Ships</summary>

- **Rename & Reorder**: Rename them, and change the order of pets, special mounts, and ships, which the game does not offer.
- **Add & Remove**: Add pets, horses, special mounts, wagons, and ships, a kind as often as you like except the ones the game has only one of (such as the legendary horses Royler, Rokade, and Camora, Phoenix, or Flagship of the East), or remove them. A ship comes with the sail and cannon it has in the game. The main one, one named by a quest, or one carrying cargo cannot be removed; neither can Blackstar, the A.T.A.G., or the first ship of the story.
- **Gear**: Change or take off what they wear, ship cannons, A.T.A.G. parts and wagon parts (wheel, lantern, cargo hold and driver’s seat) included. The gear is made new and what was worn is gone, so of what you try on, only the last stays. Removing a companion deletes what it wears too.

</details>

<details>
<summary><b>Housing</b> — House, Shop, Furniture Catalog, Pond, Insect Enclosure</summary>

- **House**: See each free-construction house's structures and placed items by kind, adding up to the game's Installed count. Activate all 15 DLC plots without finding them or sending mercenaries, export a free-construction house to a `.cdse` file, and import one into any active plot, replacing the house there. A ready-built house is switched to free construction; the furniture in it disappears, and the confirmation counts the pieces placed from the inventory, which do not come back as items. Every plot has the same 28 × 24 m build area, so a house built on one plot fits another and can be turned by 180° (not 90°). To import or rotate a house outside the normal building area or over the 1,500-object limit, enable the housing override in **Editing & Limits**. The game may be unstable without the corresponding mod. Structures the save has never had and parts you lack the knowledge for go in too; decorations go in without their items, and recalling them in the game gives those items.
- **Shop**: Inspect every DLC sawmill, restaurant, forge, and clothier, and whether it is open, closed or not owned yet; set renown (`1`–`5`) for the shops you run. A shop you have not opened, or one with no renown yet, says what to do in the game first. Export what is placed in a shop to a `.cdse` file and import it into the same shop, in this save or another; it replaces what stands there. Decorations stand where they were placed in the world, so a file fits its own shop only. They go in as placed from the furniture catalog, so taking them in gives no item.
- **Furniture Catalog**: Every piece of furniture in the game's furniture catalog (game 2.06), with its placement cost in camp currencies and the stats it brings (Service, Logging, Smithing, Smelting, Crafting, Cooking, Weaving). Filter by the game's tabs, registration, or a stat (highest first), and check what you have not registered yet to register it together, without needing the item.
- **Pond** and **Insect Enclosure**: The fish in the camp pond and the insects in the insect enclosure, with the game's count of 30 and of Special Creatures. Add the kinds the game takes as items, as often as you like up to 30 and one of each Special Creature, or remove one. A new one is placed where the last one is, so the game must have put one there first.

</details>

<details>
<summary><b>Other</b> — Time, Editing, Interface</summary>

- **Time**: Set the day and time to move the game clock to; the time it adds shows below. It never goes back.
- **Editing**: Opening a save reads every page at once, and edits preview instantly across all pages. `Ctrl+Z` / `Ctrl+Y` undo and redo, **History** lists every edit and jumps to any point with one click (kept across saves until the file is closed), and **Reset All Changes** reloads the file from disk.
- **Interface**: Follow the Windows theme or preview custom colors based on any of eight presets. Choose a startup action and adjust the interface scale in Settings.

</details>

## Safety and Save Doctor

CDSE treats save integrity as a hard constraint rather than an afterthought:

- **Two-pass validation**: Structural edits (adding, removing, or moving records) are verified against the full save schema before applying. On **Save**, data is validated before writing, then read back and re-validated — a file that fails any check is never replaced.
- **Save conflicts**. Before copying a lobby to another slot, CDSE checks whether the destination save has changed or is locked against replacement. When saving back to the same slot, it stops if the lobby it loaded has disappeared or its contents have changed beyond the item and worker number counter. If the counter is already high enough, CDSE leaves `lobby.save` untouched. You can save your edits to a separate file before reopening the slot. If a lock blocked the final write and the save is unchanged, release the lock and retry.
- **Automatic backups & `.PRISTINE.bak`**: By default, the editor asks before backing up a save and keeps the 10 newest backups plus the permanent `.PRISTINE.bak` made on first open. In **Settings → Save & Backup**, choose whether to back up automatically, ask each time or skip backups when saving. You can also change how many copies to keep. A game slot's backups go to `backups/<slot>/` beside the slot folders, because the game empties a slot folder when it saves there; other saves keep a `backups/` folder beside them. By default, each backup is also copied to the editor folder's `backups/<account>/<slot>/`. **Backup/Restore** restores or deletes them.

### Save Doctor (Experimental)

Accessible from **Other > Save Doctor** or **File > Save Doctor** without opening a save first.

- Checks every save slot (or a chosen file) read-only against the rules this editor knows, grouped like the menus — **File, Structure, Items, Adventure Journal, Maps, NPC, and Other** — and reports each area's worst result as `normal`, `suspect`, `error`, or `not checked`, with each problem listed with its repair.
- Repairs only what can be worked out from the file, after backing it up first: mission records that do not follow the game's format (which can crash the game at the title screen even for a slot that is never loaded), a signature that no longer matches contents that still read, collection box items the game shows as important items, and enchant levels past their limit. Other damage cannot be repaired, so it offers the newest backup that still opens.
- Repairs also run while the game is running; load the save in the game afterwards, since a save the game makes first overwrites the repair.
- *Note: `normal` means the known rules pass; it does not promise that the game will load the save.*

## Updates

- **Standard build** by default asks GitHub for the latest release on startup (sending nothing about you or your saves; editing works offline) and shows an **Update** button above Settings when one is available (also via **Help → Check for Updates**). Downloads are checked against the hash GitHub publishes, settings/backups/`game_data/` are kept, and if the new version does not open its window within two minutes, the previous version is put back.
- **GitHub and star buttons** (sidebar, **Help → About** and, until you press Star once, the update window; standard build only): Star uses the account signed in to [GitHub CLI](https://cli.github.com/) if this PC has it, and otherwise opens this page in the browser. Nothing is sent unless you press it.
- **Manual-update build** (`CDSE-<version>-windows-x64_manual-update.zip`, named `-noupdate` up to 1.12.0) never connects to the internet and has no update UI or GitHub links. Update manually by extracting over your existing folder; settings, backups, and `game_data/` stay.
- **Auto re-sync**: Each start compares the synced data with the installed game and this release, and re-syncs automatically if either changed, reusing unchanged images. If that sync fails, the status bar says so and the existing data stays.

> [!NOTE]
> - Releases are not code-signed, so Windows SmartScreen may warn on first launch.
> - **Upgrading from SaveUltimate 1.9.0 or earlier?** Starting with CDSE 1.12.0, the old updater cannot install new releases. Close the editor, back up its folder, extract the standard CDSE ZIP over that folder, then launch `CDSE.exe`. Update your shortcut if it still points to `SaveUltimate.exe`. CDSE 1.10.0 and later can update as usual.

## Disclaimer & Copyright

> [!WARNING]
> CDSE is an **unofficial** third-party tool. You assume all responsibility for its use; correct operation and data safety are not guaranteed. Always keep your own save backups.

Copyright in *Crimson Desert* and all game assets and data belongs to **Pearl Abyss**.

## Credits

- **[NattKh](https://github.com/NattKh/CRIMSON-DESERT-SAVE-EDITOR-AND-GAME-MODS)** — Original editor and CrimsonSaveEditor 2.1.0, on which CDSE builds.
- **potter4208467 / Potter420 & crimson_rs contributors** — Rust parsing and archive tools (archive reader derived from `crimson-rs`; MIT notice credits Tommy Tran).
- **Pretendard** — Kil Hyung-jin (orioncactus). **Rajdhani** — Indian Type Foundry. Both fonts are under the SIL Open Font License 1.1.

Built with **.NET / WPF**, **CommunityToolkit.Mvvm**, **K4os.Compression.LZ4**, **Magick.NET**, **Vortice.Windows**, and **LZ4**. Third-party notices are included in `licenses/` and **Help → About**.

## Support

[Releases](https://github.com/geonuz/crimson-desert-save-editor/releases) · [Discord (Housing & Dye Presets)](https://discord.gg/heESrXvMqj) · [Changelog](CHANGELOG.md) · [Contributing](CONTRIBUTING.md) · [Report a Bug](https://github.com/geonuz/crimson-desert-save-editor/issues/new/choose)

When reporting a bug, include your **editor version**, **game version**, **DLC status**, **steps to reproduce**, and the **error code** (e.g. `[CDSE-301]`) along with `error.log` from the program folder. Do not attach personal saves or credentials. Build, test, and packaging instructions are in [CONTRIBUTING.md](CONTRIBUTING.md).

---

<p align="center">
  <a href="LICENSE">MIT License</a> · <a href="LICENSES.md">License Scope</a> · <a href="CHANGELOG.md">Changelog</a> · <a href="CONTRIBUTING.md">Contributing</a>
</p>
<p align="center"><sub>Original CDSE code is MIT-licensed. Official releases also contain the compiled shaders of the Dressing Room, which are not open source; a build you make from this repository works without that page. Inherited MPL-2.0 code, third-party libraries, fonts, and Pearl Abyss game assets remain under their respective terms; the MIT license does not authorize redistribution of Pearl Abyss assets.</sub></p>
