# Changelog

## [Unreleased]

### New

- On the **Challenges** page, the four challenges under **Sea Legends** can now be completed. (#6)

### Fixed

- The **Dressing Room** no longer offers the five competition weapons and shields of duels, an unfinished cloak for Damiane, or the Animal Spirit, which is not equipment. (#4)
- On the **House** page, files exported from some houses built in 2.07 could not be imported again (“The house file is damaged.”). Files you already exported can now be imported. (#6)
- On the **Shops** page, **Export** now works for a shop whose name holds characters a file name cannot, such as `?` or `/`. (#7)

## [1.13.0]

### New

- The new **Dressing Room** page under **Character** shows Kliff, Oongka and Damiane in 3D with the face, gear and dyes of your save. Try on a whole armor set at once or any single piece, hide slots, go back and forth through what you tried, and dye each part as the game’s dyer does, with its material and repair level. **Apply to the save** then changes the items you own or makes missing ones in the inventory. The page **Dyes** is now called **Dye Sharing**. It needs the installed game.
- **Character → Dye Sharing:** dyes can now be imported into a save in which nothing was ever dyed.
- On the **Pets & Mounts** page you can change or take off a wagon’s wheel, lantern, cargo hold and driver’s seat.
- On the **House** page you can import straight into a ready-built house with furniture in it. The furniture disappears, and the confirmation tells you how many pieces placed from the inventory will not come back as items.

### Fixed

- The rename window on the **Pets & Mounts** page no longer calls your pet or mount a mercenary.
- The **Shop** page no longer shows a closed shop as open. Each shop is now open, closed or not owned.
- On the **House** page, a house imported from a `.shimport` file could have the placement data of its decorations garbled when the game saved it again. Import the same file again to repair a house you imported before.

### Other

- CDSE starts and opens saves faster, and switching tabs stays quick however many you have opened. The download is about 8 MB larger.
- **Dye Sharing** now shows the **Repair Level** (0–100) as the game does, instead of a grime percentage.

## [1.12.1]

Updated for Crimson Desert 2.07.03. Items, furniture, knowledge and names match the game, including the Winter Festival furniture, the Drifting Cargo Box and the smugglers' Back Alley Shops, and companions show the work skills the update added.

### Fixed

- CDSE checks the destination save for changes before writing `lobby.save`. When saving to the same slot, it stops if the loaded lobby file is missing or data other than its number counter has changed.
- Settings buttons that could appear active but ignore clicks during synchronization or update checks are now disabled while unavailable.

### Other

- The package without online updates is now named `CDSE-<version>-windows-x64_manual-update.zip` (formerly `-noupdate`), so the standard package is listed first on GitHub.

## [1.12.0]

Updated for Crimson Desert 2.07.01, including free construction in Housing.

### New

- **Main Quests and Faction Quests** show your progress by chapter, region and faction. If a quest gets stuck, you can reset a checkpoint or mark it complete. Review the changes and back up your save first. This only changes the journal. Skipped events and rewards won’t play out automatically.
- The new **Editing beyond game limits** mode is off by default. Turn it on in **Settings → Editing & Limits**, then choose which options to enable, such as recovering stuck quests, exceeding bag capacity or hiring more than 100 guest workers.
- **Settings** now lets you choose what opens at startup, when to make backups and how many to keep. Follow the Windows theme, preview custom colors or fit more on screen at 80% or 90% scale.

### Fixed

- **Select save file** now refreshes the game version when a slot is replaced and asks you to reopen it if the file changes during confirmation.

### Other

- Switching languages, opening the dye import window and importing shop layouts are faster.
- **SaveUltimate 1.9.0 or earlier** requires a one-time manual update. Close the editor, back up its folder, extract the standard CDSE ZIP there and start CDSE.exe. CDSE 1.10.0 and later can update as usual.

## [1.11.3]

Updated to work with Crimson Desert 2.07.00. The items, furniture, challenges and collection entries are updated to match the game (including removed entries and the 24 DLC fences added to the furniture catalog), and game data sync reads companion pictures from a 2.07.00 install.

### Fixed

- **Character → Dyes:** saves from game 2.07.00 show and take dyes again. The update renamed a field of dye records, so the editor could not read their dyes and refused to apply any.

## [1.11.2]

### Fixed

- **Items → Collection:** the Load Data button can be pressed again; it stayed greyed out.
- **Items → Inventory:** Release Important Item no longer moves items into an inventory without room for them; as other edits do, it says the bag does not have enough empty slots.
- **Select save file:** a double click or a held Enter no longer starts opening a save twice, and closing the window while the save loads no longer shows an error.
- **Startup:** a save given to the editor as it starts (for example dropped on CDSE.exe) now also opens on the first run, after the offered game data sync; it was left unopened.
- **All tabs:** windows with a table, such as Select save file and the item search, are freed when they close; the editor's memory use grew each time one was opened.
- **Update:** when a new version does not start and the editor rolls back, a file another program holds (such as a virus scanner) no longer stops the other files from going back; the editor itself could be left missing.
- **Items → Inventory, Item Swap (Repurchase), Character → Equipment:** switching the language updates the Owner / Stores column header right away instead of keeping the previous language until you change tabs.
- **Housing → House:** layouts with pillars on the edge of the build area, which reach half a meter past it as in the game, can now be imported; they were refused as standing outside the build area. A house with structures beyond what the game builds, or more than 1,500 placed, which mods build, now asks before it goes in and warns that the game may be unstable without that mod.
- **Housing → House:** `.shimport` layouts with stairs that have no railings can now be imported; they were reported as damaged.

### Other

- **Housing → House:** the import confirmation is shorter: what every import does comes first, then a warning section for houses built with a mod and a section for the parts left out, each only when it applies. The note under a house's counts is gone.
- **All tabs:** the editor is optimized; it starts, switches tabs and reads saves faster.

## [1.11.1]

Updated to work with Crimson Desert 2.06.01. Only saves from the verified game version are tested now; earlier 2.x saves still open and edit.

### Other

- **Update:** the update window shows the release notes with their headings, lists and bold text instead of plain text.

## [1.11.0]

### New

- **Housing → Furniture Catalog:** a new tab lists every piece of furniture in the game's furniture catalog (2.06) with its placement cost in camp currencies and its stats (Service, Logging, Smithing and more). Filter by tab, registration or stat, and check the pieces you have not registered yet and register them together. No item is needed.
- **Housing → Shop:** export the decorations placed in a shop to a file and import them into the same shop, in this save or another. They go in as placed from the furniture catalog, so taking them in gives no item.
- **Housing → Pond, Insect Enclosure:** new tabs list the fish in the camp pond and the insects in the insect enclosure, with the game's count of 30 and of Special Creatures. Add the kinds the game takes as items, up to 30 and one of each Special Creature, or remove them. The game has to have put one there first.
- **Pets & Mounts:** a kind you already have can be added again, except the ones the game has only one of, such as the legendary horses Royler, Rokade and Camora, Phoenix or Flagship of the East.
- **NPC → Mercenaries:** Apply Appearance gives a melee or ranged mercenary the look of any helmet, armor, gloves, shoes or cloak it can wear. An item you have is copied as the game does and stays yours; when you have dyed one, you choose its colors or the default ones. × takes one look off, Reset Appearance all of them. Men wear men’s clothes and women women’s; festival recruits do not change their look.
- **Select save file:** each save shows the game version that last saved it. A green mark is the version this release was checked against; a yellow one is another version, which asks before it opens; a red one is 1.x, which cannot be opened.

### Fixed

- **Housing → House:** `.shimport` layouts that leave a material slot empty can now be imported; they were reported as damaged.
- **Housing → House:** imported `.shimport` layouts no longer put room wallpaper on outside walls, a ceiling over open terraces or floor openings away from the stairs.
- **Backup/Restore:** a game slot's backups now sit in one `backups` folder beside the slot folders, one folder per slot; the game deleted them from the slot folder whenever it saved there. PRISTINE and lobby backups now also get a copy in the editor's `backups/` folder, whose folders are now named by account and slot instead of a hash. Backups in the old places move over when the save is opened.
- **Backup/Restore, Save Doctor:** a restore or repair no longer reports failure when the copy in the editor's `backups/` folder cannot be written, and a restore no longer leaves the replaced save on screen then; it warns as saving does.
- **All tabs:** copying keys or a file path no longer closes the editor while another program holds the clipboard, and an error nothing expected now shows its code instead of closing the editor.
- **Items → Inventory:** the Special Items bag that 2.06 added for DLC and Drops rewards now shows by name and has its own storage filter; it showed as Storage 4.
- **Knowledge:** removing a knowledge now also removes the record of how it was learned, so learning it again records it anew.
- **Housing → House:** structures no longer count path tiles. Structures and placed items now add up to the game’s Installed count, shown in its own column, and the details list both by kind.
- **Select save file:** the right-click menu (Load Save, Open File Location, Copy File Path) is now translated; it showed in English in every language.

### Other

- **Housing:** the Life menu is now called Housing; its tabs are House (was Housing), Shop (was Business), Furniture Catalog, Pond and Insect Enclosure.
- **All tabs:** when something cannot be done yet, such as adding to an empty pond, editing fishing records before the first catch or adding a mercenary to a save that has none, the reason now shows in a red box, or a blue one when a button in the editor does it (such as activating a plot first). What holds back a whole tab shows in a banner under the tab's header.
- **Files:** houses, dyes and shop decorations are now all exported as `.cdse` files, and an import of the wrong kind says what the file holds. `.suhouse` and `.sudye` files are no longer read.
- **NPC → Mercenaries:** the details show the mercenary’s introduction under the picture instead of the list of level, stats and skills.
- **NPC → Mercenaries:** shop staff are no longer listed; nothing about them can be changed.

## [1.10.0]

Updated to work with Crimson Desert 2.06.00.

### New

- **SaveUltimate is now CDSE** (Crimson Desert Save Editor), with a new logo, colors and fonts. The default theme is
  CDSE Obsidian; the former one is still available as Charcoal Gold. An update from 1.9.0 keeps the file name
  `SaveUltimate.exe` until the next update renames it `CDSE.exe`. Error codes now start with `CDSE-` instead of `SU-`; the numbers are unchanged.
- **History:** every edit is listed on the right. Click one to go back to that point, or forward again (Ctrl+Y).
  Saving keeps the list.
- **Items → Item Database:** add ordinary items to the inventory, one kind or several at once. The slots they take are
  shown first; quest items, keys and papers cannot be added.
- **Inventory:** raising an item that does not stack, such as equipment, above 1 adds that many separate copies with
  the same enhancement, sockets and dye.
- **Equipment:** each socket shows its gear with a picture, like pet gear, and the gear picker lists only the Abyss
  Gear that fits, each with what it does: the amount of a stat gear (Attack +2, Move Speed +4%) or the effect of a skill
  gear, and the game's description on hover. Item lists no longer have the slot column.
- **New Pets & Mounts menu:** add and remove pets, horses, special mounts, wagons and ships. A ship comes with its own
  sail and cannon. Removing one deletes what it wears. When one cannot be removed, the reason is shown: it is the main
  one, a quest names it, or it carries cargo.
- **Pets & Mounts → Equipment:** change what pets, horses, special mounts, ships and the A.T.A.G. wear, ship cannons
  and A.T.A.G. weapons included. The gear is made new and replaces what was worn.
- **Character → Dyes:** see the color, dye, material and grime of every dye part. Export checked items, or the set
  Kliff, Oongka or Damiane wears, to a file or as a code to paste in a message, and import either. For each entry, pick which of your items gets the dye,
  shown with where it is, its enhancement and its dye now, or make a new one already dyed.
- **Life → Housing:** rotate a whole free construction house by 180°.

### Fixed

- Selecting a cell no longer cuts off its text.
- Knowledge: the level box no longer goes empty after a level is applied.
- Mercenaries all show a face portrait framed like the game's mercenary list; 46 that had no picture now have one.
- Skills: Item Fishing is no longer listed; it does not appear to be in the game yet.

### Other

- New Character menu with Equipment, Skills and Dyes.
- Pet, mount and fish pictures are larger, without a background, and show each color.
- Pets & Mounts no longer lists farm animals, caught fish and internal records.
- Detail panels have fewer buttons, two to a row; rare actions are in the ⋯ menu.
- Every window has the editor's own title bar.
- Synced game images take about a third of the disk space (590 MB → 195 MB), and syncing is faster. The first start after updating syncs again once.

## [1.9.0]

### New

- **Life → Housing:** activate the DLC plots, and export or import houses.
- **NPC → Pets & Mounts:** reorder ships.
- **French, German, Spanish and Brazilian Portuguese.**
- Update notes appear in the editor's language.

### Fixed

- Knowledge: Learned From showed No record right after opening a save.
- Restoring a backup now also keeps a copy in the editor's `backups/` folder.

### Other

- Tab help is clearer. Backup/Restore help says each save keeps its 10 newest backups.

## [1.8.2]

Updated to work with Crimson Desert 2.05.01.

- **Save Doctor groups its checks by area** (File, Items, Maps and so on) and lists every problem with its repair.
- **Add Mercenary shows every choice on one page**, with pictures and skills.
- Mercenaries has a search box.
- The item swap window shows item pictures.
- Knowledge: a new **Learned From** column shows how each entry was first learned. The Key and Internal Name columns
  and the descriptions are gone.
- Fixed: after Undo, the world clock and business renown pages kept showing the undone values.
- **Each release also has a package without online updates** (`-noupdate`). It never connects to the internet; update
  it by extracting a newer version over the old folder.

## [1.8.1]

Collection documents no longer become important items, Save Doctor moves to a tab, and the game time matches the screen.

- **Fixed: documents filled into the Collection became important items.** Taken out, they were locked in the quest bag
  and could not be stored, sold or discarded. They now go in as the game stores them; filling again releases ones an
  earlier version added.
- **New: Items → Inventory → Release Important Item** moves collection documents already locked in the quest bag to the
  inventory, as reading them in the game would.
- **Save Doctor is now a tab under Other.** It works without an open save, finds and repairs important items in the
  collection box, and repairs while the game is running (backing up first).
- **Fixed: the game time was off by up to an hour.** Night (21:00–03:00) passes twice as fast as day.
- Companions is now Mercenaries and lists mercenaries only.
- Smaller changes to Knowledge, Collection, Challenges, Fishing, Equipment, Time, Item Database, backup restore and the
  window size.

## [1.8.0]

Works with Crimson Desert 2.05.00. New Collection page, and reworked Map and Skills pages.

- Works with game 2.05.00, with bundled game data refreshed for it. Saves from before 2.04 still open but are no longer
  tested.
- **New: Items → Collection.** Fill the collection box with chosen items or whole classes (documents, recipes, books,
  treasure maps, keys and more). An option also learns the knowledge each item teaches.
- **Map has three tabs:** Nodes and Places (categories on the left, their places on the right), Memory Fragments, and
  Other Environment.
- **Skills moved to Other → Skills and only does Watch and Learn**, for the 36 skills the game teaches by watching. The
  skill tree and level investment are gone; invest in the game.
- Knowledge learned in the editor is now recorded as the game records it: how it was learned, when, and a "new" mark.
- Other → Time asks for the day and time to move the clock to, instead of how much to add.
- Life → Business shows whether each shop is open and whether its renown can be edited, and if not, why.
- Raising Kliff's bond with a witch no longer changes her romance quest's count. Talk to her once in the game and the
  quest moves on from the new bond.
- Pages share one filter and count layout, and help is shorter.
- Game data sync writes knowledge and skill pictures about four times faster.
- Fixed: after switching the interface language, some text stayed in the previous language until restart.
- Fixed: Business place names and, in Japanese and Russian, NPC regions and roles showed in English.
- Fixed: broken synced game data, for example after a sync stopped part way, closed the editor at every start. It now
  starts with its bundled data and says why in the status bar.

## [1.7.0]

New Life and Other menus, and Add Mercenary on any save.

- **New: Life → Business.** See every DLC sawmill, restaurant, forge and clothier, and set the renown (1–5) of the
  shops you run. The game then pays the rewards of the levels you skipped.
- **New: Other → Time.** Move the game clock forward by days, hours and minutes.
- Add Mercenary now works even when you have no Grey-0 or festival recruit yet, and the last Grey-0 can be removed.
- Activating spires, shadow sanctums, witch hideouts and the Abyss now only adds their discovery records, like nodes,
  and leaves the quests tied to them alone.
- **Fixed:** Save As into a slot could fail with "Not a complete SAVE container" for a save opened from outside a slot.
- The editor and Save Doctor open faster.

## [1.6.0]

Festival recruits, mercenary skills and character pictures, and item numbers that stay unique after saving into another
slot.

- **New: add and remove festival recruits.** The Companions page now adds and removes the guest workers the first DLC's
  festivals recruit, besides Grey-0. Add Mercenary opens a searchable list of the people you can still recruit, or
  only Grey-0 while DLC content is hidden. Grey-0s and recruits that a workplace or camp spawn record still names cannot be
  removed, since the editor does not rewrite those records. Quest companions stay read-only. Add Mercenary now sits
  beside the category filter, and a row that cannot be removed shows a one-line reason.
- Companions show each mercenary's work skills (farming, smelting, exploration and so on) in the table and in the Add
  Mercenary list, and their effects beside the table. A skill shows as its name and tier, such as Fisherman(I) or Escort(III).
  The Level column, which the save does not fill, is gone. The companion table sorts by clicking a header; pets and mounts
  keep the game's order.
- **Fixed: saving into another slot made the game reuse item numbers.** The game keeps its next item and mercenary number
  in the slot's lobby.save, which the editor left behind, so after Save As into another slot the game handed out numbers
  the save already held. Saving a slot's save.save now writes its lobby too, with the counter past every number in the
  save, and backs up the old one.
- An added Grey-0 or recruit takes the game's next number, as a recruit in the game would, instead of one from
  900,000,000. A save outside a slot, which has no lobby, uses a number its items no longer hold.
- Companions, pets and mounts and NPC affinity show each character's journal picture in the table and its description and
  picture beside it. Pictures appear after syncing game data.
- Activating caves, towers, temples, shrines and other places now learns them to their last level, so the game ticks
  them off. Nodes still learn level 1.
- Map groups carry a Knowledge badge when they count in the Adventure Journal's knowledge, and Abyss Cressets a
  Challenges badge, instead of a count line. Group descriptions now say "map markers" where nothing reaches the
  journal's knowledge, and the Abyss Cresset note moved into its group description.
- Knowledge: the selected entry's name and description sit above the buttons, pictures are gone, and Apply Maximum
  Level and Learn All Knowledge turn off once nothing is left to raise.
- Help is rewritten for every page, with its own page for pets and mounts, and headings sit right above their lists.
- Table headers show an arrow for the sort direction. Enchant, fishing size and level, knowledge level and NPC affinity
  columns sort by number, so +10 no longer sorts between +1 and +2.

## [1.5.1]

Crimson Desert 2.04.08, translated store names and the first DLC's Abyss gears.

- Works with game 2.04.08. Its save format did not change, and bundled game data is refreshed for it.
- Repurchase shows each store by the name the game gives it, in your language. Stores used to appear under English names
  that were not always the game's own. The few stores no character runs keep an English label.
- The socket list now has every Abyss gear the game classifies as one, including the first DLC's and 20 in all that were
  missing. Gears added by later game updates appear after syncing game data. Hiding DLC content hides its gears.

## [1.5.0]

Save Doctor checks a whole save, the editor can update itself, and saves are now read and written in C# instead of by
native libraries. Verified in game with Crimson Desert 2.04.07.

- **New: Save Doctor checks each save.** File > Save Doctor shows the file, its structure, each page and item values as
  normal, suspect, error or not checked, for every slot or a file you choose. Normal means the known rules pass; it does
  not promise that the game will load the save. It repairs what the file itself can settle: mission records, a signature
  that no longer matches readable contents, and on request enchant levels past their limit. Other damage offers the
  newest backup that still opens.
- **New: updates inside the editor.** At start the editor asks GitHub for the latest release and shows an Update button
  when a newer one exists; File > Check for Updates does the same on demand. Nothing about you or your saves is sent.
  The download is checked against its published hash, your settings, backups and game data stay, and if the new version
  does not open its window the previous one is put back. Versions up to 1.4.0 must be updated by hand once.
- Synced game data is checked at every start and synced again when the game or the editor changed. Unchanged images are
  reused. A failed automatic sync shows in the status bar and keeps the data you have.
- `parc_reader.dll`, `parc_index.dll` and `parc_validation.dll` are gone: all save reading, checking and writing is now
  C#, and the build needs no C++ tools. Paths outside the Windows code page work.
- Every edit and Undo now goes through the same full check. On a large save, measured without the interface on one PC,
  opening with every page went from about 2.1 s to 0.2 s, saving from 1.3 s to 0.3 s and an edit that moves records from
  1.4 s to 0.2 s. A quantity edit went from 11 ms to about 90 ms because it is now checked in full too.
- Syncing game data reads only the client layout of 2.04.06 and later, so an older game install reports an error. Saves
  from older versions still open.
- Tests: window tests no longer start the real application, and a run stops after 5 minutes instead of waiting forever
  on a dialog nobody can close.

## [1.4.0]

Item swap fixes and more challenges. Item swap is verified in game with Crimson Desert 2.04.07. The newly enabled
challenges passed the test saves but were not checked in game.

- **Fixed: every item swap failed with `[SU-301]` on some saves.** The error names `Unrecognized FieldSaveData bytes`
  and has nothing to do with the chosen item. The parser misread an empty field record that saves from 2.03.02 onward
  can hold. The native DLLs are rebuilt from the fixed source, so the hashes of `parc_reader.dll` and `parc_index.dll`
  change in this release.
- Item Swap lists DLC equipment such as the Lumen Sword, which an outdated filter hid. The search now lists only items
  that can hold the sold item's quantity, enchantment, gems and other state, and any other swap is refused.
- Challenges: Garden of Trials, Management and Voyage can be completed. Sea Legends stays view-only because no save has
  cleared it.
- Knowledge status and fishing record sizes use the same green and yellow as challenge tables.
- Bundled game data is refreshed for 2.04.07.
- Tests: every feature is now checked on every test save that holds what it needs, with saves from at least three
  players per feature, one known gap aside.

## [1.3.0]

Fixes a crash caused by this editor, and adds a way to repair saves it damaged. Verified with Crimson Desert 2.04.06
and its first DLC.

- **Fixed: the game could crash at the title screen after completing challenges or activating Abyss Cressets.**
  Mission records this editor added lacked bytes the game expects, so the game read past them. A single such save
  crashes the game even if that slot is never loaded. Saves edited with those two features in earlier versions may be
  affected.
- **New: File > Save Doctor (Experimental).** It checks every save slot for those records and repairs them. Each save
  is backed up first and can be restored from Backup/Restore, and only the damaged records are rewritten. Close the
  game before repairing. Opening a damaged save shows a warning, and challenge or cresset edits on it are refused
  until it is repaired.
- Abyss Cressets: the DLC's 29 cressets can be activated again, together with their challenges. They were left out
  because of the crash above, whose cause was not the cressets. 12 of them use a location offset from other cressets
  because no save records their own. The challenge records for the DLC cressets follow the base game's series.
- Completed challenges now record the same used tags as the game does, per mission.
- Syncing game data works with 2.04.06. The item table layout changed in that update.
- Bundled game data is refreshed for 2.04.06.

## [1.2.1]

Save loading fix. Verified with Crimson Desert 2.04.05 and its first DLC.

- Saves with fish from crew fishing (new in 2.04.05) open again. The game stores those fish in the ship's inventory
  without an item number, which was reported as `[SU-301] Invalid or duplicated physical item.` They are listed as
  read-only items of the ship; items without a number anywhere else are still refused.

## [1.2.0]

Native parser fix. Verified with Crimson Desert 2.04.05 and its first DLC.

- Saves where a list of keys is followed directly by a stored record, such as a shop entry in a save edited by
  another editor, no longer refuse every edit that adds records. Activating map markers failed there with
  `[SU-301] Unparsed inline pointer; insertion requires parser review`. The parser took the record's first byte for
  the list's end marker and lost one internal pointer; every other tested save parses exactly as before.
- The native DLLs are rebuilt from the fixed source with the same toolchain (w64devkit 2.10.0, GCC 16.2.0), so their
  hashes change in this release.
- README lists the supported game versions in a table and what each page can edit. The error code table is gone;
  each error explains its code.

## [1.1.6]

Map page fix. Verified with Crimson Desert 2.04.05 and its first DLC.

- The map page opens for saves whose exploration fog was rewritten by another save editor. Those saves store the
  fog's jump table with 1024 slots instead of one per 64 runs, which was reported as `[SU-301] Invalid fog jump table.`
  The table is still checked slot by slot.
- Error messages from save edits are written in English and shown in Korean in the Korean interface, instead of
  always in Korean.

## [1.1.5]

Skills page fixes. Verified with Crimson Desert 2.04.05 and its first DLC.

- Opening a save no longer marks every skill as changed; only pending edits are marked.
- Learning a skill by observation that is already learned by level is marked as a change.
- Observation no longer refuses skills granted by a quest or a prior skill (Evasive Explosive Shot, Repulsion
  Emblem), and still refuses skills already learned by observation, including ones kept through a skill reset.
- Observation writes the record the game uses: a region demonstration for skills learned from one, combat
  observation for the rest. Double Jump can be learned by observation.
- Skill descriptions in every language show the default keyboard keys, such as "[F + Right Click]", instead of
  action names or "[Skill N]".
- The Skills title sits above the character tabs, and the selected tab keeps its fill after switching pages. Hovering
  a tab only brightens its text.
- Bundled game data is refreshed for 2.04.05.

## [1.1.4]

Cause of "Dll was not found." identified and guarded. Verified with Crimson Desert 2.04.04 and its first DLC.

- The cause of "Operation failed: Dll was not found." was that the `parc_*.dll` files of 1.1.2, and of earlier releases
  built the same way, needed `libwinpthread-1.dll`, which was not shipped and is missing on PCs without MinGW. 1.1.3's DLLs need only
  Windows libraries, and 1.1.4 ships the same files.
- The DLLs now link the MinGW runtime statically with any toolchain, and a test fails the release if one needs a
  library other than Windows'.
- A DLL that is present but needs a missing library is reported as `[SU-106]`, naming the missing file.

## [1.1.3]

Error codes and fixed native libraries. Verified with Crimson Desert 2.04.04 and its first DLC.

- Errors show a code such as `[SU-101]` with a message in the interface language, and the full details are appended to
  `error.log` beside `SaveUltimate.exe`. README lists the codes; include both when reporting a problem.
- When a DLL fails to load, the message names the file and the reason: missing from the program folder, access denied,
  blocked as a threat, blocked by a code integrity policy, or damaged. Earlier versions showed only "Dll was not found."
- Every release now ships the same tested `parc_*.dll` files. Earlier releases recompiled them, so their files changed
  from one release to the next.

## [1.1.2]

Native libraries ship beside the executable. Verified with Crimson Desert 2.04.04 and its first DLC.

- The editor's DLLs are now separate files next to `SaveUltimate.exe` instead of being unpacked into
  `%TEMP%\.net\SaveUltimate` on first run. Some antivirus products blocked the unpacked files, and saves failed to open
  with "Operation failed: Dll was not found." Keep the `.dll` files beside the executable.
- Nothing new is written to `%TEMP%` on startup. Folders left there by earlier versions can be deleted.

## [1.1.1]

Skill description fix. Verified with Crimson Desert 2.04.04 and its first DLC.

- Skill descriptions name the action where the game shows a key prompt ("Press [Roll] while being hit") instead of
  leaving a gap ("Press  while being hit").
- Links to other skills in descriptions show the skill's name; some showed the raw link, such as
  "Knowledge_Evade_Shot#Evasive Shot".

## [1.1.0]

Support for the first DLC (dlc_01) and game updates 2.04.00 to 2.04.04. Verified with Crimson Desert 2.04.04;
2.03.02, 2.04.00 and 2.04.03 saves still open.

Game 2.04 and the DLC
- Game data sync reads the 2.04 archive and table formats and merges installed DLC data: 8,373 items (1,566 new) with
  names in all languages, icons, and enchantment and socket rules. Bundled item data is refreshed from 2.04 for use
  before the first sync.
- Knowledge, skills, fishing and characters follow 2.04 and the DLC: 4,596 journal entries (657 new), 311 skills
  (33 new) on the updated skill trees, four new legendary fish, 7,600 character names and NPC titles.
- Challenges add the "Unknown Journey" category and the DLC missions. 417 of 445 challenges can be completed; the other
  28 DLC challenges are view-only until one challenge of their series is completed in game.
- The Map page reads and reveals the enlarged 2.04 exploration grid. Bulk actions cover the DLC region and the regions,
  caves and memory fragments added in 2.04, and Abyss Nexus travel covers 293 nexuses (27 from the DLC). The Abyss
  Cresset action covers the 101 base-game cressets only: the DLC's 29 crashed the game at the title screen when
  activated with estimated positions.
- Without the DLC installed (no `dlc/dlc_01` in the game folder), the header says so and DLC items, knowledge, fish,
  skills, challenges and map placements are hidden and refused by every edit.

NPC
- Companions, Pets & Special Mounts, and NPC Trust are separate tabs. Companions are view-only with level, skill points
  and equipment, except Grey-0 robot workers, which can be added and removed.
- Pets & Special Mounts has a tab per category; pets and special mounts can be moved up or down, which the game does
  not offer. Names are edited on this page, and every record shows its character key and instance number.
- NPC Trust leaves out pets, mounts and entries that only record a threat reward (wanted criminals, the culprit
  Corbin), and edits the extended trust stage the DLC adds (친밀도(확장), English "bond") per character, on a tab
  each for Kliff, Oongka and Damiane. Values the game left between steps of five are kept, and bonds can only be raised.
- Editing Kliff's bond with a witch also sets her "Improve your bond" mission in progress to the bond, up to its target
  of 40. Talking to her once in the game makes the quest pick up the new value. Other characters' bonds are left as
  they are, although the game lowers them when one character's bond rises.

Interface
- Wording follows the game in every language (Trust and Bond in English, 好感度 and 絆 in Japanese, Доверие and
  Симпатия in Russian), and character lists read Kliff, Oongka, Damiane everywhere.
- Items: the Equipment tab filters by owner, and the Money filter also lists currencies kept in the inventory, such
  as the DLC's Ancient Relics. Item columns read "item key" and "instance number".
- Tables keep every column header readable in all four languages, fixed-width columns no longer shrink below their
  designed width, and clipped text ends in "…" with the full text as a tooltip.
- Search boxes filter once typing pauses; a challenge search that matched every challenge went from 0.9 s to 0.1 s.
  Knowledge search no longer narrows its columns.
- Skills: a skill learned by investing can still be observed. The skill tabs line up with the other menus.

Development
- Tools `refresh-items`, `catalog-challenges`, `challenge-completion` and `catalog-knowledge` regenerate the bundled
  resources from an installed game, and a test checks the shipped resources against it.
- Tests no longer compare against the archived Python editor; private-save tests check each edit by reading it back,
  saving and undoing.

## [1.0.0]

First release of the C#/.NET edition, replacing the Python/Qt editor. Verified with Crimson Desert 2.03.02.

- Self-contained single-file Windows build; Python, Qt and Rust are no longer required.
- Inventory quantities and deletion, repurchase swaps, enchantment, sockets and Abyss Gear, item database.
- Knowledge, challenges and checkpoints, fishing records and skill trees.
- Map exploration, companion names and NPC friendship.
- All pages are read when a save is opened.
- Save backups, PRISTINE copies, restoration and exact Undo for unsaved edits.
- Native validation of structural edits and of every written save.
- Local game-data sync with translated names and item, fish and skill images, available under Save once the game folder is detected and recommended on first run.
- The header marks unsaved changes in the warning color and a completed save in the success color.
- English, Korean, Japanese and Russian interfaces with the original seven themes.
- The quest database, Raw Stream (.bin) inspection and research tools of the Python editor are not included.
