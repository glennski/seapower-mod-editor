# Sea Power Mod-Editor: Machbarkeit

Stand: 24.12.2026. Untersucht wurde die lokale Installation (Unity 6000.0.85f2, Spieldateien vom 22.11.2026).

## Fazit

Ein visueller Kitbash-Editor für Schiffe ist gut machbar. Einen fertigen haben wir nicht gefunden. Teilekatalog, Geometrie und Zusammenbau funktionieren außerhalb des Spiels bereits im Test. **Noch offen: Im Spiel selbst wurde nichts geladen.**

## Ziel

- Schiffe kitbashen: Geschütze, Starter und Radare aus dem Teilebestand des Spiels platzieren
- Neue Sensoren, Waffensysteme und Munition durch Anpassen von Daten erstellen

## Was die Spieldateien zeigen

Basis: `G:\Program Files\Steam\steamapps\common\Sea Power\Sea Power_Data\`

| Inhalt | Ort |
|---|---|
| Schiffe | `StreamingAssets/original/vessels/<id>.ini` und `<id>_variants.ini` |
| Sensoren | `StreamingAssets/original/systems/sensors.ini` |
| Waffensysteme | `StreamingAssets/original/systems/weapons.ini` |
| Munition | `StreamingAssets/original/ammunition/*.ini` |
| Namen | `StreamingAssets/original/language_*/vessel_names.ini` |
| Meshes, Texturen | `resources.assets` und `resources.assets.resS` |
| Index der Ressourcenpfade | `globalgamemanagers` (ResourceManager) |

### Aufbau eines Schiffs

- `[Models]` legt Rumpf-Mesh und Ressourcenordner fest.
- `[Submodels]` listet die Teile. Jedes Teil hat einen eigenen Abschnitt mit `Mesh`, `Material`, `Position`, `Rotation`, `Scale` und `Parent`.
- `ResourcesMeshFolder` holt ein Mesh aus dem Ordner eines anderen Schiffs. Das ist die Grundlage fürs Kitbashing.
- `[SensorSystemN]` und `[WeaponSystemN]` verbinden die Teile mit der Spiellogik.
- `[Colliders]` definiert Trefferzonen als Mesh, Box oder Kugel.
- Maßstab bei der Kidd: 1 Einheit entspricht etwa 69 m.

Der Workshop-Mod „Project 2498 Zyetseth“ (3399699218) ist so gebaut: Rumpf eines Frachters plus Teile aus acht weiteren Ordnern, ohne eigene 3D-Modelle.

### Sensoren, Waffen, eigene Modelle

- **Radar:** Typ, Rolle, Reichweite, Höhe, Kanäle, Frequenz, Leistung, Auflösung, Umdrehungen
- **Waffe:** Feuerrate, Nachladezeit, Drehgeschwindigkeit, Rückstoß, Effekte
- **Munition:** Sprengkopf, Lenkung, Signatur, Einführungsjahr
- **Eigene Modelle:** Laut Changelog lädt das Spiel OBJ-Dateien zur Laufzeit. Seit Build 367 (0.8.2) korrigiert das Flag `CORRECT_OBJ_ORIENTATION` auf Wunsch die Ausrichtung.

## Praxistest

Gelesen mit Python und UnityPy 1.25.4, ohne Änderungen an den Spieldateien:

| Prüfung | Ergebnis |
|---|---|
| Ressourcen im Index | 51.585, davon 21.436 unter `ships/` |
| Schiffs-Meshes nach Namen indexiert | 15.448 in rund 3 Sekunden |
| Teile-Verweise der 251 geprüften Schiffe | alle 6.389 in den Spieldaten vorhanden |
| Kidd aus INI und Meshes zusammengesetzt | alle 41 Teile, 42.758 Dreiecke |
| Textur dekodiert | 1 Stichprobe, erfolgreich |

Danach wurde das vordere Mk 45 der Kidd optisch durch die AK-130 der Slava ersetzt:

![Kidd mit AK-130](img/kidd_ak130.png)

| Original | Umbau |
|---|---|
| ![Bug mit Mk 45](img/bow_stock.png) | ![Bug mit AK-130](img/bow_ak130.png) |

Getauscht wurden nur die drei Meshes von Turm, Waffe und Rohren. Waffensystem und Munition sind unverändert.

## Vorhandene Werkzeuge

| Projekt | Stand |
|---|---|
| [Niroi/Sea-Power-Modelling-Tool](https://github.com/Niroi/Sea-Power-Modelling-Tool) | Gleiche Idee, aber fast nur ein leeres Gerüst (letzte Änderung Sept. 2025) |
| [ThomBenton/seapower-modding-tools](https://github.com/ThomBenton/seapower-modding-tools) | Blender-Skripte und Prüfwerkzeuge für eigene Modelle, kein Editor |
| [Sea Power Studio (Beta)](https://catalogue.smods.ru/?p=455896) | Visuell bisher nur Loadouts. Nur Suchauszug gelesen |
| [Sea Power Modding tools](https://steamcommunity.com/workshop/filedetails/?id=3837891259) | Editor für Schiffs- und Flugzeugobjekte. Nur Suchauszug gelesen, **bitte selbst ansehen** |
| `StreamingAssets/_modcreator` (lokal) | INI-Parser, der Kommentare erhält, Klonen, Validierung, ZIP-Export. 11 von 11 Tests grün. 3D-Editor nur vorgesehen |

## Stimmen aus der Community

- **Reddit:** nicht ausgewertet, da automatisierte Zugriffe gesperrt sind.
- **Steam:** Ein Modder nennt [Animationen und Collider](https://steamcommunity.com/app/1286220/discussions/0/4631484881841440934/) zeitaufwendig und erwähnt sichtbare Reste entfernter Systeme (Nov. 2024).
- **Einstieg:** Empfohlen wird [Molotis Kitbashing-Guide](https://steamcommunity.com/sharedfiles/filedetails/?id=3369747503). Er war nicht abrufbar.

## Risiken und Grenzen

- **Fest verbaute Teile:** Was im Rumpf-Mesh steckt, lässt sich nicht einzeln entfernen, bei der Kidd offenbar die Harpoon-Starter. Es bleibt nur, sie zu überdecken oder ein eigenes Modell zu verwenden.
- **Abhängigkeiten:** Zu einem Geschütz gehören Waffensystem, Magazin, Feuerleitradar, Feuerwinkel, Collider und teils Animationen. Der Editor sollte Waffen als komplettes Paket übernehmen.
- **Fehleranfälligkeit:** Falsche INI-Werte führen teils zu Abstürzen. `StreamingAssets/knowledgebase.md` enthält bereits Regeln, die sich als automatische Prüfung eignen.
- **Weitergabe:** Meshes nur aus der lokalen Installation lesen und nicht mitliefern. Die EULA ist noch nicht geprüft.

## Vorschlag

Den Kern von `_modcreator` in dieses Projekt übernehmen und um einen 3D-Editor (Three.js) ergänzen.

1. **Spieltest:** AK-130-Umbau als Mini-Mod bauen und im Spiel prüfen
2. **3D-Ansicht:** Schiff laden, Teile auswählen, verschieben und drehen
3. **Katalog:** Waffen und Radare als komplette Pakete per Drag-and-drop einsetzen
4. **Sensor- und Waffeneditor:** Formulare mit Vorlagen und Prüfung

## Offene Punkte

- [ ] Lädt der Umbau fehlerfrei im Spiel?
- [ ] Was kann „Sea Power Modding tools“ tatsächlich?
- [ ] Molotis Guide lesen
- [ ] EULA prüfen
