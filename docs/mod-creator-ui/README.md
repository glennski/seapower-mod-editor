# Sea Power Mod Creator · Entwicklungsübergabe

Der aktuelle Designstand liegt in [Reißbrett](sea-power-werft-ux.figcraft). Die Frame-Nummern unten bezeichnen Ansichten in diesem Dokument. Ziel ist eine native Desktop-Oberfläche mit 1440 × 900 als Entwurfsreferenz. Die vorhandenen Frames wurden direkt überarbeitet. Farben, Button-Stile und Zustände kommen aus Sea Power. Die Chrome des Editors verwendet kompaktere Abstände, Material Icons Sharp und unabhängige einklappbare Seitenbereiche.

- [Mod-Auswahl](sea-power-mod-auswahl-desktop.png) und [Vorlagenauswahl](sea-power-vorlagenauswahl-desktop.png)
- [Werft](sea-power-werft-ux.png) und [Schriftgrößentabelle](sea-power-desktop-typografie.png)
- [UX-Review mit Layoutmaßen](sea-power-ux-review.md) und [Hintergrundrecherche](sea-power-mod-creator-recherche.md)

Der Reißbrett-Prototyp simuliert die Interaktionen mit Beispieldaten. Die Hintergrundrecherche enthält ergänzende Vorschaubilder aus früheren Entwurfsständen. Bei Abweichungen sind die aktuelle Reißbrett-Datei und die gewünschte Bedienung unten maßgeblich.

## Einstieg im vorhandenen C#-Code

| Bereich | Datei und Einstieg |
| --- | --- |
| Spielmenü und Host | [Plugin.cs](../../src/SeaPowerModCreator/Plugin.cs) |
| Mod-Auswahl, Metadaten, Projektliste, Vorlagensuche und Import | [Ui/Menu.cs](../../src/SeaPowerModCreator/Ui/Menu.cs), `MenuScreens.Start`, `NewMod`, `Mod`, `Templates`, `Create` |
| Gemeinsame NoesisGUI-Bauteile und Stile | [Ui/Kit.cs](../../src/SeaPowerModCreator/Ui/Kit.cs), `Kit.Text`, `Caption`, `Title`, `Button`, `Box`, `Tabs`, `Dialog` |
| Mod-Ordner, Einheitenindex, Validierung und Klon | [Core/Project.cs](../../src/SeaPowerModCreator/Core/Project.cs), `ModProject`, `UnitCatalog`, `Ini` |
| Werft, Teilekatalog, Montage und Speicherübergang | [Werft/Editor.cs](../../src/SeaPowerModCreator/Werft/Editor.cs), `Editor.Show`, `Begin`, `Confirm`, `Undo`, `SaveDialog` |
| Testbecken und Spawn | [Werft/Testbecken.cs](../../src/SeaPowerModCreator/Werft/Testbecken.cs), `Open`, `Spawn` |
| Systemvergleich und Projektkopien | [Ui/Systems.cs](../../src/SeaPowerModCreator/Ui/Systems.cs), [Core/Systems.cs](../../src/SeaPowerModCreator/Core/Systems.cs) |
| Modell- und Materialvorschau | [Werft/Renders.cs](../../src/SeaPowerModCreator/Werft/Renders.cs), `Preview`, `Inspect` |

Der aktuelle Code legt Mods und Einheiten bereits an und lädt echte Vorlagen. Beim Anlegen einer Mod springt `NewMod` derzeit zu `Mod(mod, 1, created: true)`, also in die Metadaten. `Mod` blendet **Systeme** bei leeren Projekten aus. Der Einheitenbereich öffnet beim Zeilenklick direkt die Werft. `Create` öffnet die Werft derzeit für jede importierte Einheit. `Templates` hat schon eine Live-Suche. Beim Rückweg aus dem Anlegedialog übergibt der Aufruf die Kategorie und Vorlagen-ID, der Suchtext geht dabei verloren. Der Teilekatalog in `Editor.cs` ist noch eine horizontale Kartenausgabe. An diesen Einstiegspunkten lässt sich das Verhalten gezielt an den Entwurf anpassen.

## Projektmenüs und Import

| Frame | Gestaltung und gewünschtes Verhalten |
| --- | --- |
| **01 / 05 · Hauptmenü und Mod-Auswahl** | **Mod Creator** öffnet die Mod-Auswahl. Links auswählbare lokale Mods, rechts Name, Einheitenzahl, Version und Ordner. **Mod-Daten** öffnet die Metadaten der Auswahl. **Mod öffnen** oder `Enter` führt zum Einheitenbereich. **Neue Mod** oder `Strg+N` öffnet 03. **Zurück** oder `Esc` führt ins Hauptmenü. |
| **03 · Neue Mod** | Name und daraus abgeleiteter Zielordner. **Mod anlegen** prüft Name und Ordner-ID, legt den Projektordner mit `_info.ini` an und öffnet **07**. Fehler bleiben am Feld sichtbar. `Enter` bestätigt eine gültige Eingabe. **Abbrechen** führt zur Mod-Auswahl. |
| **06 / 06c · Mod-Daten** | Kompakter Projektkopf und die Reiter **Einheiten**, **Mod-Daten**, **Systeme**. Anzeigename, Spielversion und Beschreibung stehen über dem Dateipfad. **Speichern & weiter** speichert und kehrt zu 07 oder 07B zurück. Bei einem Schreibfehler bleibt der Entwurf erhalten. |
| **07 · Leeres Projekt** | **Einheit hinzufügen** öffnet 08. **Mod-Daten** und **Systeme** sind auch beim leeren Projekt erreichbar. **Mod-Auswahl** öffnet 05. |
| **07B · Einheiten-Browser** | Liste mit Name, interner ID, Typ und Status. Suche und Filter **Alle**, **See**, **Luft**, **Land** wirken gemeinsam. Zeilenklick öffnet das Detail rechts. Eine separate Checkbox markiert für Mehrfachaktionen. Die Details zeigen Vorschau, Vorlage und Projektdatei. **In Werft öffnen** startet ausdrücklich den Editor für unterstützte Einheiten. |
| **08, 08b–d · Vorlagenauswahl** | Kategorie, Suche, Treffer und Detail bleiben in einem Dialog. `Strg+F` fokussiert die Live-Suche. **×** leert die Suche. Zeilenklick aktualisiert Vorschau, Herkunft und Einheit-ID. Bei null Treffern bleibt **Vorlage verwenden** deaktiviert. Fehlende Vorschauen erhalten einen erklärenden Zustand. Die Daten kommen aus dem Basisspiel und aktiven Mods. |
| **09 / 09b · Einheit anlegen** | Neue Projekt-ID und Anzeigename, Zieldatei, Begleitdateien und Herkunft vor dem Schreiben anzeigen. **Zurück zur Vorlage** stellt Kategorie, Suchtext und Auswahl wieder her. Kidd führt nach erfolgreicher Erstellung zur Werft. Die A-4P-, 100-mm-TK- und Workshop-Beispiele führen danach zur Projektliste. Bei einer Kollision oder einem Schreibfehler bleibt der Entwurf offen. |

**Löschen in 07B:** **Einheit löschen** betrifft die Detailansicht, **Auswahl löschen** die markierte Gruppe. Die Bestätigung listet die Namen auf. Projektverweise vor der Änderung prüfen. Der Blockierdialog nennt im Beispiel die Mission „Hafenzufahrt“ und deren Datei. Bei einem Verweis in einer Gruppe bleibt der gesamte Löschvorgang offen. Erfolgreiches Löschen aktualisiert Liste, Details und Zähler. **Rückgängig** stellt die zusammengehörigen Dateien und Einträge gemeinsam wieder her.

## Werft, Katalog und Testbecken

- **11 · Werft.** Zwei unabhängig einklappbare Seitenbereiche flankieren die 3D-Ansicht. Offen sind **Am Schiff** 208 px und **Eigenschaften** 260 px breit. Klick in der Teilehierarchie und Klick im Modell wählen dasselbe Teil aus. Auswahl, Verschieben und Drehen aktualisieren XYZ-Griff und Inspektor. Ein bestätigter Drag ist eine zusammenhängende Rückgängig-Aktion.
- **Teile hinzufügen.** Button oder `Strg+K` öffnet den Katalog unten über der Werft. Eine vertikale, virtualisierte Liste kombiniert Kategorie, Quelle und Suche. Die Vorschau bleibt beim Scrollen sichtbar. Eine Anfrage ohne Treffer bietet einen Rückweg über **×** oder **Filter zurücksetzen**. **Teil ersetzen** öffnet denselben Katalog mit dem bestehenden Teil als Bezug. Quelle und verwendetes Spielsystem sind getrennte Angaben.
- **26 / 27 · Montage.** **Platzieren**, unterstütztes Ziehen oder `Enter` wechselt in die Montagevorschau. Ein gültiger Punkt hebt sich hervor und die Vorschau rastet an ihm ein. **Einfügen** bestätigt. Bei fehlendem Montagepunkt ist die Aktion deaktiviert. **Abbrechen** verwirft die Vorschau. **Rückgängig** setzt die letzte bestätigte Bearbeitung in Modell, Hierarchie und Eigenschaften zurück.
- **29–34 · Speichern und Testbecken.** **Speichern & testen** zeigt Einheit und betroffene Dateien. **Speichern & öffnen** validiert und schreibt den Stand vor dem Öffnen des Testbeckens. Dort bleiben Dateistand und tatsächlich geladene Revision sichtbar. **Einheit neu spawnen** startet den Versuch. Erfolg aktualisiert die geladene Revision. Ein Ladefehler erhält den letzten erfolgreichen Stand und zeigt die konkrete Ursache.
- **37–40 · Systeme.** System als Projektkopie öffnen. Links eigene Werte, rechts fachlich vergleichbare Referenzen. Fehlende Felder kennzeichnen. Einzelne Werte übernehmen, rückgängig machen und die Kopie unter eigener System-ID speichern. Die Zuordnung zu einer Einheit erfolgt über eine eigene bestätigte Änderung des Verweises.
- **41–46 · Materialvorschau.** **Material ansehen** oder **Quelle und Material** öffnet die Detailvorschau im aktuellen Kontext. Ladezustand, gerendertes Modell und fehlende Textur sichtbar machen. **PNG für Doku** ist eine optionale Aktion innerhalb der Vorschau.

## Schrift und Abnahme

Textrollen in `Kit` an die Tabelle in **Primitives und Rollen** anbinden. Roboto in logischen Pixeln, jeweils Schriftgröße / Zeilenhöhe: Metadaten **12/16**, Feldbeschriftung **13/18**, Kontrolltext **14/20**, Abschnitt **16/22**, Dialogtitel **22/28**, Projekttitel **26/32**. Die Klickflächen und die Spielzustände für primäre, sekundäre und deaktivierte Buttons aus den vorhandenen Komponenten übernehmen.

1. Über das Spielmenü eine Mod anlegen, Metadaten speichern und je eine See-, Luft- und Landeinheit importieren. Projekt erneut öffnen und Dateien, Varianten und Staffeln prüfen.
2. Suche und Kategorie in 07B kombinieren. Eine freie Einheit löschen und wiederherstellen. Eine referenzierte Einheit aufrufen und Blockierdialog prüfen.
3. Beide Werft-Panels unabhängig einklappen. Einen Teilekatalog mit realistischem Datenumfang filtern. Platzierung mit und ohne Montagepunkt sowie Rückgängig prüfen.
4. Einen gespeicherten Stand extern im selben Mod-Ordner öffnen. Eine parallele Dateiänderung beim In-Game-Speichern erkennen und beide Arbeitsstände erhalten.
5. Den zuletzt gespeicherten Stand im Testbecken neu spawnen. Erfolg und Fehlerzustand prüfen. Neue Einheit-ID und geänderte bereits registrierte ID separat testen.
