# Sea Power Mod Creator · UX-Review und Entwurf

## Bestehenden Ablauf überarbeiten

Der Mod Creator übernimmt Sea Powers dunkle Oberflächen, die vorhandenen Button-Zustände, die rote Akzentfarbe und Material Icons Sharp. Kompaktere Zeilen und einheitliche Abstände geben Listen und Vorschauen mehr Platz. Der Ablauf führt vom Hauptmenü über die Mod-Auswahl und die Einheiten zur Werft. Alle Produktansichten wurden in den vorhandenen Frames bearbeitet. Die zwei Layoutstudien für weitere Fenstergrößen sind aus dem Dokument entfernt.

| Bereich | Befund | Änderung im Reißbrett |
| --- | --- | --- |
| Werft | Die drei hohen Bedienbereiche konkurrieren mit dem Modell. Im alten Layout standen der 3D-Ansicht 820 × 519 px zur Verfügung. | Kompakte Werkzeugzeile mit Auswahl, Verschieben und Drehen. Bei 1440 × 900 misst die neue Arbeitsfläche 972 × 780 px. Beide Seiten lassen sich einklappen. |
| Einfügen und Ersetzen | Im alten Teilekatalog unten waren Herkunft und Verwendungszweck schlecht zu erkennen. Drei sichtbare Kacheln helfen bei großen Quellen wenig. | **Am Schiff** zeigt vorhandene Teile. **Teile hinzufügen** öffnet einen Katalog von unten. **Teil ersetzen** öffnet denselben Katalog mit dem bestehenden Teil als Bezug. |
| Einheiten und Vorlagen | Projektliste und Vorlagensuche haben zwei verschiedene Aufgaben. | 07B zeigt die Einheiten der geöffneten Mod mit Detailansicht und Löschablauf. Die Vorlagensuche hat eigene Filter für See, Luft und Land und zeigt zur Vorlage die Quelle und die Einheit-ID. |
| Systeme | Der Wertevergleich war durch hohe Karten und weite Wege von der Speicheraktion getrennt. | Eigene Werte und Vergleich bleiben nebeneinander, mit kompakteren Rahmendaten und kürzerem Weg zum Speichern. |
| Montage und Test | Erst der Übergang vom ausgewählten Teil zum Montagepunkt und vom Dateistand zur geladenen Instanz macht die Bearbeitung überprüfbar. | Vorhandene Montage- und Speicher-Screens nutzen den neuen Arbeitsbereich. Im Testbecken zeigt ein schmalerer Inspektor weiter Dateistand und tatsächlich geladene Revision. |

## Katalog für den echten Datenumfang

Der lokale Katalog-Cache enthielt bei der Auswertung 483 Schiffsdateien aus sieben Quellen. Nach derselben Deduplizierung wie im vorhandenen `PartCatalog` ergeben sich **2.472 Teile**, darunter 270 Sensoren, 211 Waffen, 1.986 Aufbauten und fünf Waffenmodelle. Das ist eine Momentaufnahme der geladenen Quellen. Im Prototyp enthält die Kombination **Sensoren → PLAN Pack** alle 17 passenden Datensätze dieses Ausschnitts, mit scrollbarer Liste und einem festen Vorschaufenster.

- **Finden.** Eine kombinierbare Kategorie- und Quellenauswahl begrenzt die Liste. Die Suche ist für Name, technische ID und Spenderschiff vorgesehen. Der Klickprototyp zeigt die Beispielanfragen `30N6E1_FCR` und `radarzz`, inklusive genau eines Treffers, keiner Treffer und Zurücksetzen. Die Liste zeigt Typ und Quelle auch bei gleichnamigen Teilen.
- **Prüfen.** Die ausgewählte Vorlage zeigt Modell, Herkunft und den Einbaukontext. Die Beispielvorschau zeigt den Radarkopf der Baugruppe. **Material ansehen** bleibt am Teil erreichbar. Beim Ersetzen zeigt der Katalog, welches Teil im Schiff gemeint ist. In einer späteren Umsetzung sollte der Filter für kompatible Teile zusätzlich den Grund für ausgeschlossene Treffer erklären.
- **Einbauen.** **Platzieren** führt zum Montagepunkt, **Einfügen** bestätigt die Änderung. Ziehen bleibt ein schneller Weg. `Strg+K` öffnet den Katalog, `Esc` schließt ihn, `Enter` startet die Platzierung des ausgewählten Teils. Im laufenden Spiel muss der Katalogfokus Kamera- und Spielkürzel abfangen und nach dem Schließen an den vorherigen Fokus zurückgeben.

## Projektmenüs auf Desktop

- **Mod-Auswahl (05).** Links stehen die lokalen Mods. Rechts stehen Anzahl der Einheiten, Spielversion, Ordner und der direkte Einstieg in Mod-Daten. **Neue Mod** und **Mod öffnen** stehen gemeinsam in der Aktionsleiste. `Strg+N` öffnet den Dialog, `Enter` das gewählte Projekt und `Esc` das Hauptmenü.
- **Neue Mod (03).** Ein Name genügt. Der angezeigte Zielordner macht sichtbar, wo die Mod landet. **Mod anlegen** führt unmittelbar zur leeren Einheitenliste (07). Dort sind **Mod-Daten** und **Systeme** als Reiter erreichbar. Mod-Daten (06 und 06c) bündeln Anzeigename, Spielversion und Beschreibung.
- **Erste Einheit (07, 08 und 09).** **Erste Einheit hinzufügen** öffnet die Vorlagenauswahl. See, Luft und Land lassen sich im selben Dialog wechseln. Im Prototyp sind Kidd-Klasse, A-4P und 100-mm-TK durchspielbar. Für Luft und Land zeigt die Vorschau einen Hinweis und **Einheit anlegen** führt zur Projektliste. Bei der Kidd-Klasse führt **Anlegen & öffnen** zur Werft. Die Projektliste 07B bleibt der Einstieg für vorhandene Mods und enthält den bestehenden Löschablauf.

## Schrift und Bedienflächen

| Referenz | Beobachtung im Code und in der Oberfläche |
| --- | --- |
| FigCraft | 11 egui-Punkte für Text und Buttons, 10 für Metadaten, 13 für Überschriften. Die interaktive Mindestgröße beträgt 24 × 24. Die Screenshots zeigen, wie schmale Seitenleisten, Ebenenbaum und Arbeitsfläche zusammenspielen. [Screenshots](https://getartcraft.com/apps/figcraft) · [Theme-Code](https://github.com/storytold/figcraft/blob/main/crates/ui-egui/src/theme.rs) |
| PhotoCraft | Die Schriftgröße der Oberfläche lässt sich unabhängig von der Leinwand einstellen. Das Theme definiert vier Stufen. Dockbreite und Dialogabstand haben eigene Größenwerte. [Screenshots](https://getartcraft.dev/apps/photocraft) · [Theme-Code](https://github.com/storytold/photocraft/blob/main/crates/ui-egui/src/theme.rs) · [Größenvorgaben](https://github.com/storytold/photocraft/blob/main/crates/ui-egui/src/app/sizes.json) |
| DesignCraft | 10 egui-Punkte für Metadaten, 11 für Text und Buttons, 15 für Überschriften. Dichte Werkzeugleisten und kompakte Eigenschaftenansichten geben der Leinwand Raum. [Screenshots](https://getartcraft.dev/apps/designcraft) · [Theme-Code](https://github.com/storytold/designcraft/blob/main/crates/ui-egui/src/theme.rs) |

Der Sea-Power-Entwurf trennt Schriftrollen, Klickflächen und Abstände. Die Tabelle liegt im bestehenden Abschnitt **Primitives und Rollen**. Ihre Werte gelten als logische Pixel im Entwurf. Die Zeilenhöhen sind Vorgaben für die Umsetzung. Container, Farben und Zustände der Buttons folgen den vorhandenen Sea-Power-Komponenten.

| Rolle | Roboto · Schriftgröße / Zeilenhöhe | Verwendung |
| --- | --- | --- |
| Metadaten | 12 / 16 | Pfade, IDs, Zähler und Tastenkürzel |
| Feldbeschriftung | 13 / 18 | Feldlabels und Statusdetails |
| Kontrolltext | 14 / 20 | Buttons, Listen und Eingabewerte |
| Abschnitt | 16 / 22 | Panelköpfe und Abschnitte |
| Dialogtitel | 22 / 28 | Dialoge und Arbeitsvorgänge |
| Projekttitel | 26 / 32 | Projektübersicht und Mod-Daten |

## Layout und Umsetzung

**Desktop-Referenz 1440 × 900.** Der Werft-Rahmen hat eine 208 px breite Hierarchie und einen 260 px breiten Eigenschaftenbereich. Beide Panels lassen sich unabhängig einklappen. Die Mitte füllt den verfügbaren Platz. Die NoesisGUI-Umsetzung kann dafür feste Seitenbreiten und eine füllende Grid-Spalte nutzen. Die Spielskalierung wird später am laufenden Build geprüft. [NoesisGUI · Layout und Panels](https://www.noesisengine.com/docs/Gui.Core.LayoutPanelTutorial.html)

Anschließend die aktuelle horizontale Kartenausgabe mit 40 Einträgen durch eine vertikale, virtualisierte Liste ersetzen. Suche und Filter arbeiten auf demselben Index. Modellvorschauen für sichtbare Treffer kommen aus dem Cache oder werden auf Anforderung erzeugt. Abnahme mit 2.472 Einträgen, langen Quellennamen, doppelten Anzeigenamen, leerem Trefferbild und einer fehlenden Modellvorschau. Das Layout soll dabei Zeilenhöhe, Fokus und Auswahl stabil halten. [NoesisGUI · VirtualizingStackPanel](https://www.noesisengine.com/docs/Gui.Core._VirtualizingStackPanel.html)

Die Prüfungen am Klickprototyp decken die Navigation zu den Projektansichten sowie Einklappen, Filter, Montage, Rückgängig und den Wechsel zum Testbecken ab. Die Prüfung im Spiel steht aus. Dort sind Noesis-Fokus, Suchlatenz, Vorschauaufwand, Spielskalierung und konfliktfreie Tastaturbedienung zu messen.

## Recherche und verwendete Skills

- **Glennskis UI Agent** hat die Arbeit im bestehenden Reißbrett-Dokument, die Sea-Power-Vorgaben und die wiederverwendbaren Bauteile bestimmt.
- **UI/UX Pro Max** diente als Regelwerk für Layout, Fokus, Labels und Fehlerzustände. Beim Abruf hatte das GitHub-Repository rund 169.000 Sterne. [Skill und Regelwerk](https://github.com/nextlevelbuilder/ui-ux-pro-max-skill)
- **Impeccable** hat die Kritik an Hierarchie und unnötiger kognitiver Last strukturiert. Rund 130.000 GitHub-Sterne beim Abruf. [Kritik-Rubrik](https://github.com/pbakaus/impeccable/blob/main/skill/reference/critique-rubric.md)
- **Emil Kowalskis Break UI** gab die Prüffälle für lange Werte, große Ergebnismengen und leere Zustände vor. Rund 68.000 Sterne für das Skill-Repository, keine Einzelbewertung des Skills. [Break UI](https://github.com/emilkowalski/skills/blob/main/skills/break-ui/SKILL.md)

Für diesen Editor sind aus der 2026er Recherche vor allem anpassbare Arbeitsbereiche, kontextbezogene Bedienelemente, klar geführte Tastaturwege und die Qualität des Ablaufs hinter dem Screen relevant. Figma belegt minimierbare Seitenleisten und schnell durchsuchbare Assets. Unreal dokumentiert einen bei Bedarf geöffneten Content Drawer mit Filtern und optionalem Andocken. Für Sea Power sind daraus die getrennte Schiffshierarchie und der Einfügekatalog entstanden. [NN/g · State of UX 2026](https://www.nngroup.com/articles/state-of-ux-2026/) · [Figma · Navigation und Seitenleiste](https://help.figma.com/hc/en-us/articles/360039831974-Explore-the-navigation-bar-and-left-sidebar) · [Epic · Content Browser und Content Drawer](https://dev.epicgames.com/documentation/unreal-engine/content-browser-in-unreal-engine?application_version=5.9)

[Desktop-Prototyp als Reißbrett-Datei](sea-power-werft-ux.figcraft) · [Mod-Auswahl](sea-power-mod-auswahl-desktop.png) · [Vorlagenauswahl](sea-power-vorlagenauswahl-desktop.png) · [Schriftgrößentabelle](sea-power-desktop-typografie.png) · [Werft](sea-power-werft-ux.png)
