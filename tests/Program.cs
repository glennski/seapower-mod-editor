// Runs the file logic against the installed game data; writes only into a temp folder.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ModCreator.Core;

var game = args.Length > 0 ? args[0] : @"G:\Program Files\Steam\steamapps\common\Sea Power";
var original = Path.Combine(game, "Sea Power_Data", "StreamingAssets", "original");
var temp = Path.Combine(Path.GetTempPath(), "modcreator-test-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(temp);
var failed = 0;
void Check(bool ok, string what)
{
    Console.WriteLine((ok ? "ok   " : "FAIL ") + what);
    if (!ok) failed++;
}

try
{
    var baseGame = new Source { Name = "Basisspiel", Path = original, IsBase = true };
    var sources = new List<Source> { baseGame };

    var mod = ModProject.Create(temp, "Ostsee Refits", "0.9.3");
    Check(mod.Folder == "ostsee-refits", "mod folder slug");
    mod.Description = "Test";
    mod.SaveInfo();
    Check(ModProject.ListLocal(temp).Single().Description == "Test", "mod data round trip");
    Check(ModProject.Validate(temp, "Ostsee Refits") != null, "existing mod name rejected");
    Check(mod.Units().Count == 0, "new mod has no units");

    var ships = UnitCatalog.List(sources, Domain.See);
    var kidd = ships.Single(u => u.Id == "usn_ddg_kidd");
    Check(kidd.Name == "Kidd" && kidd.Nation == "US", $"Kidd template: {kidd.Name} / {kidd.ClassName} / {kidd.Type} / {kidd.Nation}");
    Check(UnitCatalog.List(sources, Domain.Luft).Count > 0, "aircraft templates");
    Check(UnitCatalog.List(sources, Domain.Land).Count > 0, "land templates");

    var id = mod.SuggestUnitId(kidd);
    Check(id == "ostsee_refits_kidd", "unit id " + id);
    var record = mod.CreateUnit(kidd, sources, id, "Kidd · Ostsee-Refit");
    Check(File.Exists(Path.Combine(mod.Path, "vessels", id + "_variants.ini")), "variants copied");
    Check(mod.Units().Single().Name == "Kidd · Ostsee-Refit", "unit listed with name");

    var doc = new ShipDoc(File.ReadAllText(Path.Combine(mod.Path, "vessels", id + ".ini")));
    var parts = doc.Parts();
    Check(parts["MK45_Gun_1"].Parent == "MK45_Turret_1", "submodel tree");
    Check(parts["MK45_Turret_1"].Kind == PartKind.Waffe, "turret is a weapon: " + parts["MK45_Turret_1"].Label);
    var closure = doc.Closure("MK45_Turret_1");
    Check(closure.Contains("MK45_Gun_1") && closure.Contains("MK45_Barrel_1") && !closure.Contains("MK45_Turret_2"), "turret closure: " + string.Join(" ", closure));

    var catalog = PartCatalog.Build(sources);
    Check(catalog.Count > 100, "catalog parts: " + catalog.Count);
    var loose = catalog.Where(p => p.Kind == "Aufbau").ToList();
    var bound = catalog.Where(p => p.Kind == "Rumpfteil").ToList();
    bool Placed(CatalogPart p) => p.Doc.Parts()[p.Root].Position.Any(v => v != 0f);
    Check(loose.Count > 0 && loose.All(Placed) && bound.Count > 0 && !bound.Any(Placed),
        $"hull-bound parts told apart: {bound.Count} bound (e.g. {string.Join(", ", bound.Take(3).Select(p => p.Title))}), {loose.Count} movable");

    var mk45 = catalog.First(p => p.Ship == "usn_ddg_kidd" && p.Root == "MK45_Turret_1" || p.Title.Contains("MK45") && p.Kind == "Waffe");
    var before = doc.Text;
    int Count(string key) => int.Parse(doc.Get(key + "Systems", "NumberOf" + key + "Systems"));
    var weapons = Count("Weapon");
    var sensors = Count("Sensor");
    doc.Checkpoint();
    var added = doc.AddPart(mk45.Doc, mk45.Root, "", new[] { 0f, 0.131f, 0.5f }, new float[3]);
    Check(Count("Weapon") == weapons + 1, "weapon system appended");
    Check(Count("Sensor") == sensors, $"existing fire control reused ({mk45.Title} from {mk45.Ship}, sensors {sensors}->{Count("Sensor")}: {doc.Get("SensorSystem" + Count("Sensor"), "SystemName")})");
    var system = "WeaponSystem" + Count("Weapon");
    Check(added.Contains(doc.Get(system, "Mount")), "mount remapped to " + doc.Get(system, "Mount"));
    Check(doc.Ini.HasSection(doc.Get(system, "AssociatedMagazine")) && doc.Get(system, "AssociatedMagazine") != "WeaponMagazineMK45_1", "own magazine " + doc.Get(system, "AssociatedMagazine"));
    Check(doc.Get(added[0], "ResourcesMeshFolder").Length > 0 && doc.Get(added[0], "Material").Length > 0, "model resources written");
    Check(doc.SubmodelNames().Contains(added[0]) && doc.Parts()[added[0]].Position[2] == 0.5f, "part registered at position");
    Check(doc.Undo() && doc.Text == before, "undo restores the file exactly");
    Check(doc.Redo() && doc.Text != before, "redo");
    doc.Undo();

    // A part from a ship with other sensors must still end up wired to sensors that exist.
    var foreign = catalog.First(p => p.Kind == "Waffe" && !p.Ship.StartsWith("usn") && p.Doc.SystemsOf(p.Doc.Closure(p.Root)).Count > 0);
    var more = doc.AddPart(foreign.Doc, foreign.Root, "", new[] { 0f, 0.2f, 0f }, new float[3]);
    var last = "WeaponSystem" + Count("Weapon");
    Check(doc.Get(last, "AssociatedSensors").Split(',').All(s => s.Trim().Length == 0 || doc.Ini.HasSection(s.Trim())),
        $"foreign weapon {foreign.Title} from {foreign.Ship}: sensors '{doc.Get(last, "AssociatedSensors")}'");

    var model = catalog.First(p => p.Kind == "Waffe" && !p.Ship.StartsWith("usn"));
    var mount = doc.Get("WeaponSystem7", "Mount");
    var position = doc.Get("MK45_Turret_1", "Position");
    var changed = doc.ReplaceModel("MK45_Turret_1", model.Doc, model.Root);
    Check(changed.Count > 0 && doc.Get("MK45_Turret_1", "Position") == position && doc.Get("WeaponSystem7", "Mount") == mount,
        "replace keeps mounting point and system: " + model.Title);
    Check(doc.Get("MK45_Turret_1", "Mesh") == model.Doc.Get(model.Root, "Mesh"), "replace swaps the mesh");

    var systems = SystemCatalog.Load(sources);
    var deck = systems.First(s => s.File == "modules" && s.Id == "FlightDeck");
    var copy = new SystemEntry { Id = SystemCatalog.SuggestId(mod, deck, systems), File = deck.File, Type = deck.Type, Source = baseGame };
    copy.Values.AddRange(deck.Values);
    Check(copy.Id == "ostsee_flight_deck", "system id " + copy.Id);
    SystemCatalog.Save(mod, copy, new Dictionary<string, string> { { "X", "Airfield" } });
    var own = SystemCatalog.Load(new[] { new Source { Name = mod.Name, Path = mod.Path } }).Single();
    Check(own.Id == copy.Id && own.Values.Count == copy.Values.Count, "system copy written");
    var group = systems.Where(s => s.File == "modules" && s.Type == deck.Type).Select(s => s.Id).ToList();
    Check(group.Contains("Airfield") && group.Contains("Cable") && group.Count < 8, $"flight deck siblings ({deck.Type}): {string.Join(" ", group)}");
    // The catalog is built on the game's main thread, so it must be quick with every subscribed mod.
    var workshop = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(game)), "workshop", "content", "1286220");
    if (Directory.Exists(workshop))
    {
        var everything = new List<Source> { baseGame };
        everything.AddRange(Directory.GetDirectories(workshop).Select(d => new Source { Name = Path.GetFileName(d), Path = d, IsWorkshop = true }));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var full = PartCatalog.Build(everything);
        watch.Stop();
        Check(watch.Elapsed.TotalSeconds < 10, $"catalog with {everything.Count} sources: {full.Count} parts in {watch.Elapsed.TotalSeconds:F1} s");
        var cacheFile = Path.Combine(temp, "catalog.tsv");
        PartCatalog.Build(everything, cacheFile);
        watch.Restart();
        var cached = PartCatalog.Build(everything, cacheFile);
        Check(watch.Elapsed.TotalSeconds < 2 && cached.Select(p => p.Key + p.Title + p.Kind).SequenceEqual(full.Select(p => p.Key + p.Title + p.Kind)),
            $"cached catalog is the same and fast: {watch.Elapsed.TotalSeconds:F2} s");
        watch.Restart();
        var allSystems = SystemCatalog.Load(everything);
        Check(watch.Elapsed.TotalSeconds < 5, $"systems with all sources: {allSystems.Count} in {watch.Elapsed.TotalSeconds:F1} s");
    }
}
catch (Exception e)
{
    Console.WriteLine("FAIL " + e);
    failed++;
}
finally
{
    Directory.Delete(temp, true);
}
Console.WriteLine(failed == 0 ? "ALL OK" : failed + " FAILED");
return failed;
