# Änderungsprotokoll

## [Unreleased]

### Neu

- Auf der Seite **Herausforderungen** lassen sich jetzt auch die vier Herausforderungen unter **Sea Legends** abschließen.

### Behoben

- Die **Umkleide** bietet die fünf Wettkampfwaffen und -schilde für Duelle, einen unfertigen Umhang für Damiane und den Tiergeist, der keine Ausrüstung ist, nicht mehr an.
- Auf der Seite **Haus** ließen sich die exportierten Dateien mancher in 2.07 gebauter Häuser nicht wieder importieren, weil sie als beschädigt galten. Bereits exportierte Dateien funktionieren jetzt ebenfalls.

## [1.13.0]

### Neu

- Die neue Seite **Umkleide** unter **Charakter** zeigt Kliff, Oongka und Damiane in 3D mit Gesicht, Ausrüstung und Färbung aus deinem Spielstand. Probiere ein ganzes Set oder einzelne Teile an, blende Plätze aus, mache Anproben rückgängig oder wiederhole sie und färbe jedes Teil wie im Spiel, samt Material und Reparaturstufe. **Auf den Spielstand anwenden** ändert dann deine Gegenstände oder erstellt fehlende im Inventar. Die Seite **Färbung** heißt jetzt **Färbung teilen**. Das installierte Spiel wird benötigt.
- **Charakter → Färbung teilen:** Färbungen lassen sich jetzt auch in einen Spielstand importieren, in dem noch nie etwas gefärbt wurde.
- Auf der Seite **Haustiere und Transportmittel** lassen sich Rad, Laterne, Frachtraum und Fahrersitz eines Wagens wechseln oder abnehmen.
- Auf der Seite **Haus** lässt sich jetzt direkt in ein fertiges Haus mit Möbeln importieren. Die Möbel verschwinden; die Rückfrage nennt, wie viele aus dem Inventar platzierte Möbel nicht als Gegenstände zurückkommen.

### Behoben

- Das Fenster zum Umbenennen auf der Seite **Haustiere und Transportmittel** spricht nicht mehr von einem Söldner.
- Die Seite **Laden** zeigt einen geschlossenen Laden nicht mehr als geöffnet an. Jeder Laden ist jetzt geöffnet, geschlossen oder nicht im Besitz.
- Auf der Seite **Haus**: Bei einem aus einer `.shimport`-Datei importierten Haus konnten die Platzierungsdaten der Dekorationen verfälscht werden, wenn das Spiel erneut speicherte. Ein früher importiertes Haus wird repariert, wenn du dieselbe Datei erneut importierst.

### Sonstiges

- CDSE startet und öffnet Spielstände schneller, und der Wechsel zwischen Tabs bleibt schnell, egal wie viele Sie geöffnet haben. Der Download ist etwa 8 MB größer.
- **Färbung teilen** zeigt jetzt wie im Spiel die **Reparaturstufe** (0–100) statt eines Schmutzanteils in Prozent.

## [1.12.1]

An Crimson Desert 2.07.03 angepasst. Gegenstände, Möbel, Wissen und Namen entsprechen dem Spiel, darunter die Winterfest-Möbel, die Treibgutkiste und die Hinterhofläden der Schmuggler, und Begleiter zeigen die Arbeitsfähigkeiten, die das Update hinzugefügt hat.

### Behoben

- CDSE prüft vor dem Schreiben von `lobby.save`, ob sich der Zielspielstand geändert hat. Fehlt im selben Slot die geladene Lobbydatei oder haben sich andere Daten als der Nummernzähler geändert, bricht CDSE das Speichern ab.
- Während der Synchronisierung oder der Suche nach Updates sind Schaltflächen für Einstellungen, die bisher nicht auf Klicks reagierten, jetzt deaktiviert.

### Sonstiges

- Das Paket ohne Online-Updates heißt jetzt `CDSE-<Version>-windows-x64_manual-update.zip` (bisher `-noupdate`), damit auf GitHub das Standardpaket zuerst steht.

## [1.12.0]

Aktualisiert für Crimson Desert 2.07.01, einschließlich des freien Bauens.

### Neu

- **Hauptquests und Fraktionsquests** zeigen den Fortschritt nach Kapitel, Region und Fraktion. Wenn eine Quest feststeckt, kannst du eine Etappe zurücksetzen oder abschließen. Erstelle vorher ein Backup und prüfe die Änderungen. Nur das Tagebuch ändert sich. Übersprungene Ereignisse und Belohnungen werden nicht automatisch nachgeholt.
- Der neue Modus **Bearbeitung über die Spiel-Limits hinaus** ist standardmäßig aus. Schalte ihn unter **Einstellungen → Bearbeitung & Limits** ein und aktiviere dann die gewünschten Optionen einzeln, etwa Questwiederherstellung, Überschreiten der Taschenkapazität oder mehr als 100 Gastarbeiter.
- In den **Einstellungen** kannst du die Startansicht sowie Zeitpunkt und Anzahl der Backups wählen. Übernimm das Windows-Design, sieh dir eigene Farben in der Vorschau an oder zeige mit 80 % oder 90 % Skalierung mehr Inhalte an.

### Behoben

- Die **Spielstandauswahl** aktualisiert die Spielversion, wenn ein Spielstand ersetzt wird. Ändert sich die Datei während der Bestätigung, wirst du gebeten, sie erneut zu öffnen.

### Sonstiges

- Sprachwechsel, Öffnen des Farbimportfensters und Import von Ladeneinrichtungen sind schneller.
- **SaveUltimate 1.9.0 oder älter** erfordert ein einmaliges manuelles Update. Schließe den Editor, sichere seinen Ordner, entpacke die Standard-ZIP von CDSE in diesen Ordner und starte CDSE.exe. Ab CDSE 1.10.0 funktionieren Updates wie gewohnt.

## [1.11.3]

An Crimson Desert 2.07.00 angepasst. Gegenstände, Möbel, Herausforderungen und Sammlungseinträge entsprechen nun dem Spielstand des Updates (entfernte Einträge sind weg, 24 DLC-Zäune sind im Möbelkatalog neu dabei), und die Synchronisierung der Spieldaten liest Begleiterbilder aus einer 2.07.00-Installation.

### Behoben

- **Charakter → Färbung:** Spielstände aus Version 2.07.00 zeigen und übernehmen wieder Färbungen. Das Update hat ein Feld der Färbedaten umbenannt, daher konnte der Editor sie nicht lesen und lehnte jedes Anwenden ab.

## [1.11.2]

### Behoben

- **Gegenstände → Sammlung:** Die Schaltfläche „Daten laden“ lässt sich wieder drücken; sie blieb ausgegraut.
- **Gegenstände → Inventar:** „Wichtigen Gegenstand freigeben“ verschiebt keine Gegenstände mehr in ein Inventar ohne Platz; wie bei anderen Bearbeitungen heißt es, dass der Beutel nicht genug freie Plätze hat.
- **Spielstand wählen:** Ein Doppelklick oder gehaltenes Enter öffnet einen Spielstand nicht mehr zweimal, und das Schließen des Fensters während des Ladens zeigt keinen Fehler mehr.
- **Start:** Ein beim Start übergebener Spielstand (etwa auf CDSE.exe gezogen) öffnet sich jetzt auch beim ersten Start, nachdem die angebotene Synchronisierung der Spieldaten fertig ist; er blieb ungeöffnet.
- **Alle Tabs:** Fenster mit einer Tabelle, etwa „Spielstand wählen“ und die Gegenstandssuche, werden beim Schließen freigegeben; der Speicherverbrauch des Editors wuchs mit jedem Öffnen.
- **Update:** Startet eine neue Version nicht und der Editor stellt die alte wieder her, hält eine von einem anderen Programm (etwa einem Virenscanner) gesperrte Datei die übrigen nicht mehr auf; der Editor selbst konnte fehlen.
- **Gegenstände → Inventar, Gegenstandstausch (Rückkauf), Charakter → Ausrüstung:** Beim Sprachwechsel aktualisiert sich die Spaltenüberschrift Besitzer / Läden sofort, statt erst nach einem Tabwechsel.
- **Wohn-System → Haus:** Layouts mit Pfeilern am Rand des Baubereichs, die wie im Spiel einen halben Meter hinausragen, lassen sich jetzt importieren; sie wurden als außerhalb des Baubereichs abgelehnt. Ein Haus mit Bauwerken außerhalb dessen, was das Spiel bauen lässt, oder mehr als 1.500 platzierten Objekten (mit Mods gebaut) warnt jetzt, dass das Spiel ohne diese Mod instabil werden kann, und wird nach Bestätigung importiert.
- **Wohn-System → Haus:** `.shimport`-Layouts mit Treppen ohne Geländer lassen sich jetzt importieren; sie galten als beschädigt.

### Sonstiges

- **Wohn-System → Haus:** Die Importbestätigung ist kürzer: Was jeder Import tut, steht zuerst; eine Warnung für mit einer Mod gebaute Häuser und die ausgelassenen Teile erscheinen nur, wenn sie zutreffen. Der Hinweis unter den Zahlen eines Hauses entfällt.
- **Alle Tabs:** Der Editor ist optimiert; Start, Tabwechsel und das Lesen von Spielständen gehen schneller.

## [1.11.1]

An Crimson Desert 2.06.01 angepasst. Getestet werden jetzt nur noch Spielstände der geprüften Spielversion; ältere 2.x-Spielstände lassen sich weiterhin öffnen und bearbeiten.

### Sonstiges

- **Update:** Das Aktualisierungsfenster zeigt die Versionshinweise mit Überschriften, Listen und Fettdruck statt als reinen Text.

## [1.11.0]

### Neu

- **Wohn-System → Möbelkatalog:** Ein neuer Tab zeigt alle Möbel des Möbelkatalogs im Spiel (2.06) mit Platzierungskosten in Lagerwährungen und Werten (Kundenbedienung, Holzfällen, Schmiedekunst usw.). Filtern Sie nach Tab, Registrierung oder Wert und haken Sie nicht registrierte Möbel an, um sie gemeinsam zu registrieren. Der Gegenstand wird nicht benötigt.
- **Wohn-System → Laden:** Die in einem Laden platzierte Dekoration lässt sich in eine Datei exportieren und in denselben Laden importieren, in diesem oder einem anderen Spielstand. Sie kommen als aus dem Möbelkatalog platziert hinein; beim Aufnehmen entsteht kein Gegenstand.
- **Wohn-System → Teich, Insektenkäfig:** Neue Tabs zeigen die Fische im Lagerteich und die Insekten im Insektenkäfig, dazu wie im Spiel die Belegung von 30 und die Zahl der legendären Kreaturen. Fügen Sie die Arten hinzu, die das Spiel als Gegenstand annimmt – bis 30 und von jeder legendären Kreatur eine – oder entfernen Sie sie. Das Spiel muss zuerst eines dort hineingesetzt haben.
- **Haustiere und Transportmittel:** Eine Art, die schon vorhanden ist, lässt sich erneut hinzufügen, außer denen, die es im Spiel nur einmal gibt, etwa die legendären Pferde Royler, Rokade und Camora, Phönix oder Kommandoschiff des Ostens.
- **NPC → Söldner:** Aussehen anwenden gibt einem Nah- oder Fernkampfsöldner das Aussehen jedes Helms, jeder Rüstung, jedes Handschuhs, Schuhs oder Umhangs, den er tragen kann. Ein eigener Gegenstand wird wie im Spiel übernommen und bleibt dir; hast du einen gefärbt, wählst du seine Farben oder die Standardfarben. × legt ein Aussehen ab, Erscheinungsbild zurücksetzen alle. Männer tragen Männerkleidung, Frauen Frauenkleidung; Festrekruten ändern ihr Aussehen nicht.
- **Spielstand wählen:** Jeder Spielstand zeigt die Spielversion, die ihn zuletzt gespeichert hat. Grün ist die Version, mit der diese Version geprüft wurde; gelb eine andere Version, die vor dem Öffnen nachfragt; rot ist 1.x, das sich nicht öffnen lässt.

### Behoben

- **Wohn-System → Haus:** `.shimport`-Layouts mit leerem Materialplatz lassen sich jetzt importieren; sie galten als beschädigt.
- **Wohn-System → Haus:** importierte `.shimport`-Layouts haben keine Zimmertapete mehr an Außenwänden, keine Decke über offenen Terrassen und keine Bodenöffnungen abseits der Treppen.
- **Sicherung/Wiederherstellung:** Sicherungen eines Spielplatzes liegen jetzt in einem gemeinsamen Ordner `backups` neben den Slot-Ordnern, ein Ordner je Slot; das Spiel löschte sie aus dem Slot-Ordner, sobald es dort speicherte. PRISTINE- und Lobby-Sicherungen bekommen jetzt auch eine Kopie im Ordner `backups/` des Editors, dessen Unterordner jetzt nach Konto und Slot statt nach einem Hash benannt sind. Sicherungen an den alten Orten werden beim Öffnen des Spielstands verschoben.
- **Sicherung/Wiederherstellung, Spielstand-Doktor:** Wiederherstellen und Reparieren melden keinen Fehler mehr, wenn die Kopie im Ordner `backups/` des Editors nicht geschrieben werden kann, und nach dem Wiederherstellen bleibt dann nicht mehr der ersetzte Spielstand angezeigt; wie beim Speichern erscheint nur eine Warnung.
- **Alle Tabs:** Das Kopieren von Schlüsseln oder eines Dateipfads schließt den Editor nicht mehr, während ein anderes Programm die Zwischenablage belegt, und ein unerwarteter Fehler zeigt jetzt seinen Code, statt den Editor zu schließen.
- **Gegenstände → Inventar:** Die Tasche Spezialgegenstände, die 2.06 für DLC- und Drops-Belohnungen eingeführt hat, erscheint mit Namen statt als Lager 4 und hat einen eigenen Lagerfilter.
- **Wissen:** Wird Wissen entfernt, wird auch festgehalten, wie es gelernt wurde, entfernt; erneut gelernt, wird es neu festgehalten.
- **Wohn-System → Haus:** Bauwerke zählen keine Wegfelder mehr. Bauwerke und platzierte Objekte ergeben jetzt die Zahl Platziert des Spiels, die eine eigene Spalte hat, und die Details listen beide nach Art auf.
- **Spielstand wählen:** Das Rechtsklickmenü (Spielstand öffnen, Dateispeicherort öffnen, Dateipfad kopieren) ist jetzt übersetzt; es erschien in jeder Sprache auf Englisch.

### Sonstiges

- **Wohn-System:** Das Menü Alltag heißt jetzt Wohn-System; seine Tabs sind Haus (bisher Wohn-System), Laden (bisher Geschäft), Möbelkatalog, Teich und Insektenkäfig.
- **Alle Tabs:** Was noch nicht geht – etwa in einen leeren Teich setzen, Angelrekorde vor dem ersten Fang bearbeiten oder einen Söldner in einem Spielstand ohne Söldner hinzufügen –, zeigt den Grund jetzt in einem roten Kasten, oder in einem blauen, wenn eine Schaltfläche im Editor es erledigt (etwa zuerst das Grundstück aktivieren). Was einen ganzen Tab sperrt, steht als Leiste unter dessen Kopfzeile.
- **Dateien:** Häuser, Färbungen und Ladendekorationen werden jetzt alle als `.cdse`-Dateien exportiert, und ein Import der falschen Art sagt, was die Datei enthält. `.suhouse`- und `.sudye`-Dateien werden nicht mehr gelesen.
- **NPC → Söldner:** Die Details zeigen die Vorstellung des Söldners unter dem Bild statt der Liste von Stufe, Werten und Fertigkeiten.
- **NPC → Söldner:** Ladenpersonal wird nicht mehr aufgeführt; an ihm lässt sich nichts ändern.

## [1.10.0]

An Crimson Desert 2.06.00 angepasst.

### Neu

- **Aus SaveUltimate wird CDSE** (Crimson Desert Save Editor), mit neuem Logo, neuen Farben und Schriften. Standarddesign ist CDSE Obsidian; das bisherige gibt es weiter als Kohle und Gold. Nach dem Update von 1.9.0 heißt die Programmdatei bis zum nächsten Update weiter `SaveUltimate.exe`, danach `CDSE.exe`. Fehlercodes beginnen jetzt mit `CDSE-` statt `SU-`; die Nummern bleiben gleich.
- **Verlauf:** Alle Änderungen stehen rechts. Ein Klick führt zu diesem Zeitpunkt zurück oder wieder vor (Strg+Y). Speichern behält ihn.
- **Gegenstände → Gegenstandsdatenbank:** gewöhnliche Gegenstände ins Inventar legen, eine Art oder mehrere auf einmal. Die nötigen Plätze werden vorher gezeigt; Questgegenstände, Schlüssel und Schriften gehen nicht.
- **Inventar:** Wird die Menge eines nicht stapelbaren Gegenstands erhöht, etwa Ausrüstung, entstehen ebenso viele einzelne Kopien mit gleicher Verstärkung, Sockeln und Färbung.
- **Ausrüstung:** Jeder Sockel zeigt seine Ausrüstung mit Bild, wie bei Haustieren, und die Auswahl listet nur passende Abyss-Ausrüstung, jeweils mit ihrer Wirkung: dem Wert einer Werte-Ausrüstung (Angriff +2, Bewegungstempo +4 %) oder dem Effekt einer Fertigkeits-Ausrüstung, mit der Spielbeschreibung beim Darüberfahren. Gegenstandslisten haben keine Spalte Platz mehr.
- **Neues Menü Haustiere und Transportmittel:** Haustiere, Pferde, besondere Transportmittel, Wagen und Segelschiffe hinzufügen und entfernen. Ein Schiff kommt mit Segel und Kanone. Beim Entfernen wird auch die Ausrüstung gelöscht. Lässt sich etwas nicht entfernen, steht der Grund dabei: Haupttier, von einer Quest genannt oder beladen.
- **Haustiere und Transportmittel → Ausrüstung:** Ausrüstung von Haustieren, Pferden, besonderen Transportmitteln, Schiffen und A.T.A.G. wechseln, auch Schiffskanonen und A.T.A.G.-Waffen. Sie wird neu erstellt und ersetzt die getragene.
- **Charakter → Färbung:** Farbe, Färbemittel, Material und Schmutz jedes Teils ansehen. Auswahl oder das Set von Kliff, Oongka oder Damiane in eine Datei oder als Code zum Einfügen in eine Nachricht exportieren und beides importieren. Für jeden Eintrag wählen, welcher eigene Gegenstand die Färbung bekommt – mit Ort, Verbesserung und aktueller Färbung –, oder ihn bereits gefärbt neu erstellen.
- **Alltag → Wohn-System:** ein ganzes frei gebautes Haus um 180° drehen.

### Behoben

- Beim Auswählen einer Zelle wird ihr Text nicht mehr abgeschnitten.
- Wissen: Das Stufenfeld wird nach dem Anwenden nicht mehr leer.
- Alle Söldner zeigen ein Gesichtsporträt wie in der Söldnerliste des Spiels; 46 ohne Bild haben jetzt eines.
- Fähigkeiten: Gegenstände angeln wird nicht mehr gelistet; es scheint im Spiel noch nicht umgesetzt zu sein.

### Sonstiges

- Neues Menü Charakter mit Ausrüstung, Fähigkeiten und Färbung.
- Bilder von Haustieren, Transportmitteln und Fischen sind größer, ohne Hintergrund und je Farbe verschieden.
- Haustiere und Transportmittel zeigt kein Vieh, keine gefangenen Fische und keine internen Daten mehr.
- Weniger Schaltflächen, zwei pro Zeile; Seltenes steht im Menü ⋯.
- Alle Fenster haben die Titelleiste des Editors.
- Synchronisierte Spielbilder belegen etwa ein Drittel des Speicherplatzes (590 MB → 195 MB), und die Synchronisierung ist schneller. Beim ersten Start nach dem Update wird einmal neu synchronisiert.

## [1.9.0]

### Neu

- **Alltag → Wohn-System:** DLC-Grundstücke freischalten, Häuser exportieren und importieren.
- **NPC → Haustiere und Transportmittel:** Schiffe neu anordnen.
- **Französisch, Deutsch, Spanisch und brasilianisches Portugiesisch.**
- Update-Hinweise erscheinen in der Sprache des Editors.

### Behoben

- Wissen: „Gelernt durch“ zeigte direkt nach dem Öffnen eines Spielstands „Kein Eintrag“.
- Beim Wiederherstellen einer Sicherung bleibt jetzt auch eine Kopie im Ordner `backups/` des Editors.

### Sonstiges

- Die Hilfe der Tabs ist klarer. Die Hilfe zu Sicherung/Wiederherstellung nennt, dass pro Spielstand die 10 neuesten Sicherungen bleiben.
