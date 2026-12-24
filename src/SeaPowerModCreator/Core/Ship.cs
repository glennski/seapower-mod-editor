using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using SeaPower.AircraftEditor;

namespace ModCreator.Core
{
    public enum PartKind { Gruppe, Mesh, Sensor, Waffe }

    public sealed class Part
    {
        public string Name;
        public string Parent;
        public string Label;
        public PartKind Kind;
        public string SystemName = "";
        public float[] Position;
        public float[] Rotation;
        public readonly List<Part> Children = new List<Part>();
    }

    /// <summary>A unit definition: its submodel tree and the systems wired to those submodels.</summary>
    public sealed class ShipDoc
    {
        static readonly Regex SystemSection = new Regex(@"^(Sensor|Weapon)System(\d+)$", RegexOptions.IgnoreCase);

        public RawIniDocument Ini { get; private set; }
        readonly Stack<string> _undo = new Stack<string>();
        readonly Stack<string> _redo = new Stack<string>();

        public bool CanUndo => _undo.Count > 0;
        public bool CanRedo => _redo.Count > 0;

        IniIndex _index;
        RawIniDocument _indexed;

        /// <summary>Indexed view of Ini for reading; Ini itself is only used to write.</summary>
        IniIndex Read
        {
            get
            {
                if (_indexed != Ini) _index = new IniIndex(_indexed = Ini);
                return _index;
            }
        }

        public ShipDoc(string text) => Ini = RawIniDocument.Parse(text);

        public string Text => Ini.Serialize();

        /// <summary>Call before a change so it can be undone.</summary>
        public void Checkpoint()
        {
            _undo.Push(Text);
            _redo.Clear();
        }

        public bool Undo() => Swap(_undo, _redo);
        public bool Redo() => Swap(_redo, _undo);

        bool Swap(Stack<string> from, Stack<string> to)
        {
            if (from.Count == 0) return false;
            to.Push(Text);
            Ini = RawIniDocument.Parse(from.Pop());
            return true;
        }

        public string Get(string section, string key) => Read.Get(section, key)?.Trim() ?? "";

        // ---------- submodels ----------

        public List<string> SubmodelNames()
        {
            var section = Read.Has("Submodels") ? "Submodels" : "Models";
            return Read.Keys(section)
                .Where(k => k.Key.StartsWith("SubModel", StringComparison.OrdinalIgnoreCase))
                .Select(k => k.Value.Trim())
                .Where(n => n.Length > 0 && Read.Has(n))
                .ToList();
        }

        public IEnumerable<string> SystemSections(string type) => Read.Sections
            .Where(s => { var m = SystemSection.Match(s); return m.Success && m.Groups[1].Value.Equals(type, StringComparison.OrdinalIgnoreCase); })
            .ToList();

        IEnumerable<string> AllSystemSections() => Read.Sections.Where(s => SystemSection.IsMatch(s)).ToList();

        static IEnumerable<string> Tokens(string value) =>
            (value ?? "").Split(',').Select(v => v.Trim()).Where(v => v.Length > 0);

        /// <summary>Submodel names a system section refers to (mount, container, gun, radar ...).</summary>
        HashSet<string> References(string system, HashSet<string> submodels) =>
            new HashSet<string>(Read.Keys(system).SelectMany(k => Tokens(k.Value)).Where(submodels.Contains),
                StringComparer.OrdinalIgnoreCase);

        public static string Pretty(string name) => name.Replace('_', ' ').Trim();

        (List<string> names, List<HashSet<string>> refs) _links;
        RawIniDocument _linksDoc;
        int _linksVersion;

        /// <summary>Submodel names and which of them each system mentions; Closure is called once per part.</summary>
        (List<string> names, List<HashSet<string>> refs) Links()
        {
            if (_linksDoc == Ini && _linksVersion == Ini.Version) return _links;
            _linksDoc = Ini;
            _linksVersion = Ini.Version;
            var names = SubmodelNames().ToList();
            var set = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
            return _links = (names, AllSystemSections().Select(s => References(s, set)).ToList());
        }

        Dictionary<string, Part> _parts;
        RawIniDocument _partsDoc;
        int _partsVersion;

        /// <summary>The part tree, rebuilt only after the file changed. Do not modify the arrays in place.</summary>
        public Dictionary<string, Part> Parts()
        {
            if (_parts != null && _partsDoc == Ini && _partsVersion == Ini.Version) return _parts;
            _partsDoc = Ini;
            _partsVersion = Ini.Version;
            return _parts = BuildParts();
        }

        Dictionary<string, Part> BuildParts()
        {
            var names = SubmodelNames();
            var set = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
            var parts = new Dictionary<string, Part>(StringComparer.OrdinalIgnoreCase);
            foreach (var name in names)
            {
                var parent = Get(name, "Parent");
                parts[name] = new Part
                {
                    Name = name,
                    Parent = set.Contains(parent) && !parent.Equals(name, StringComparison.OrdinalIgnoreCase) ? parent : "",
                    Label = Pretty(name),
                    Kind = PartKind.Mesh,
                    Position = Core.Ini.Vec(Get(name, "Position")),
                    Rotation = Core.Ini.Vec(Get(name, "Rotation")),
                };
            }
            foreach (var part in parts.Values)
                if (part.Parent.Length > 0) parts[part.Parent].Children.Add(part);

            foreach (var system in AllSystemSections())
            {
                var mount = Get(system, "Mount");
                if (mount.Length == 0 || !parts.TryGetValue(mount, out var part)) mount = Get(system, "ContainerBase");
                if (mount.Length == 0 || !parts.TryGetValue(mount, out part)) continue;
                var isWeapon = system.StartsWith("Weapon", StringComparison.OrdinalIgnoreCase);
                part.Kind = isWeapon ? PartKind.Waffe : PartKind.Sensor;
                part.SystemName = Get(system, "SystemName");
                if (part.SystemName.Length > 0) part.Label = part.SystemName;
            }
            foreach (var part in parts.Values)
                if (part.Kind == PartKind.Mesh && part.Children.Count > 0) part.Kind = PartKind.Gruppe;
            return parts;
        }

        /// <summary>The part itself, everything below it and everything its systems also move.</summary>
        public List<string> Closure(string root)
        {
            var (names, refs) = Links();
            // Only systems that name the root can pull further parts in.
            var mine = refs.Where(r => r.Contains(root)).ToList();
            var result = new List<string> { root };
            var seen = new HashSet<string>(result, StringComparer.OrdinalIgnoreCase);
            bool grew;
            do
            {
                grew = false;
                foreach (var name in names)
                {
                    if (seen.Contains(name)) continue;
                    if (seen.Contains(Get(name, "Parent")) || mine.Any(r => r.Contains(name)))
                    {
                        seen.Add(name);
                        result.Add(name);
                        grew = true;
                    }
                }
            } while (grew);
            return result;
        }

        public List<string> SystemsOf(ICollection<string> parts)
        {
            var set = new HashSet<string>(parts, StringComparer.OrdinalIgnoreCase);
            return AllSystemSections().Where(s => References(s, set).Count > 0).ToList();
        }

        public void SetTransform(string part, float[] position, float[] rotation)
        {
            Ini.Set(part, "Position", Core.Ini.Vec(position[0], position[1], position[2]));
            if (rotation[0] != 0 || rotation[1] != 0 || rotation[2] != 0 || Read.Get(part, "Rotation") != null)
                Ini.Set(part, "Rotation", Core.Ini.Vec(rotation[0], rotation[1], rotation[2]));
        }

        // ---------- borrowing parts ----------

        string Unique(string name)
        {
            var candidate = name;
            for (var i = 2; Read.Has(candidate); i++) candidate = name + "_" + i;
            return candidate;
        }

        void Register(string name)
        {
            var list = Read.Has("Submodels") ? "Submodels" : "Models";
            var max = Read.Keys(list)
                .Select(k => Regex.Match(k.Key, @"^SubModel(\d+)$", RegexOptions.IgnoreCase))
                .Where(m => m.Success)
                .Select(m => int.Parse(m.Groups[1].Value))
                .DefaultIfEmpty(0).Max();
            Ini.Set(list, "SubModel" + (max + 1), name);
            if (list == "Models" && Read.Get("Models", "NumberOfSubModels") != null)
                Ini.Set("Models", "NumberOfSubModels", (max + 1).ToString());
        }

        /// <summary>Appends an empty [SensorSystemN] / [WeaponSystemN] and raises the count.</summary>
        string NewSystem(string type)
        {
            var list = type + "Systems";
            var countKey = "NumberOf" + type + "Systems";
            int.TryParse(Read.Get(list, countKey)?.Trim(), out var count);
            var name = type + "System" + (count + 1);
            if (Read.Has(name)) Ini.RemoveSection(name);
            Ini.Set(list, countKey, (count + 1).ToString());
            Ini.AddSection(name);
            return name;
        }

        /// <summary>Points mesh and material of a submodel at the donor's resources.</summary>
        void SetModel(string section, ShipDoc donor, string donorSection)
        {
            string Or(string key, string fallbackKey)
            {
                var value = donor.Get(donorSection, key);
                return value.Length > 0 ? value : donor.Get("Models", fallbackKey);
            }
            var mesh = donor.Get(donorSection, "Mesh");
            if (mesh.Length == 0) return;
            Ini.Set(section, "ResourcesMeshFolder", Or("ResourcesMeshFolder", "ResourcesFolder"));
            Ini.Set(section, "RootMesh", Or("RootMesh", "ResourcesRoot"));
            Ini.Set(section, "Mesh", mesh);
            Ini.Set(section, "ResourcesMaterialFolder", Or("ResourcesMaterialFolder", "ResourcesFolder"));
            Ini.Set(section, "Material", Or("Material", "ResourcesMaterial"));
        }

        static readonly string[] ModelKeys = { "ResourcesMeshFolder", "RootMesh", "Mesh", "ResourcesMaterialFolder", "Material" };

        void CopySubmodel(string name, ShipDoc donor, string donorSection, string parent)
        {
            Ini.CopySection(donor.Ini, donorSection, name);
            SetModel(name, donor, donorSection);
            if (parent.Length > 0) Ini.Set(name, "Parent", parent);
            else Ini.RemoveKey(name, "Parent");
            Register(name);
        }

        /// <summary>Inserts the donor's part with its systems and magazines.</summary>
        /// <returns>The new submodel names, the part's root first.</returns>
        public List<string> AddPart(ShipDoc donor, string donorRoot, string parent, float[] position, float[] rotation)
        {
            var closure = donor.Closure(donorRoot);
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var name in closure)
            {
                var target = Unique(name);
                for (var i = 2; !taken.Add(target); i++) target = Unique(name + "_" + i);
                map[name] = target;
            }

            foreach (var name in closure)
            {
                var donorParent = donor.Get(name, "Parent");
                var newParent = name == donorRoot ? parent : map.TryGetValue(donorParent, out var p) ? p : parent;
                CopySubmodel(map[name], donor, name, newParent);
            }
            var root = map[donorRoot];
            // Siblings that hung next to the root (not below it) keep their offset to it.
            var origin = Core.Ini.Vec(donor.Get(donorRoot, "Position"));
            var donorRootParent = donor.Get(donorRoot, "Parent");
            foreach (var name in closure.Skip(1))
            {
                if (map.ContainsKey(donor.Get(name, "Parent")) || !donor.Get(name, "Parent").Equals(donorRootParent, StringComparison.OrdinalIgnoreCase)) continue;
                var p = Core.Ini.Vec(donor.Get(name, "Position"));
                Ini.Set(map[name], "Position", Core.Ini.Vec(position[0] + p[0] - origin[0], position[1] + p[1] - origin[1], position[2] + p[2] - origin[2]));
            }
            SetTransform(root, position, rotation);
            AddSystems(donor, map, position);
            return closure.Select(n => map[n]).ToList();
        }

        void AddSystems(ShipDoc donor, Dictionary<string, string> map, float[] position)
        {
            var systems = donor.SystemsOf(map.Keys.ToList());
            var sensorMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var magazines = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var weapons = new List<string>();

            foreach (var source in systems.Where(s => s.StartsWith("Sensor", StringComparison.OrdinalIgnoreCase)))
                sensorMap[source] = CopySystem("Sensor", donor, source, map);
            foreach (var source in systems.Where(s => s.StartsWith("Weapon", StringComparison.OrdinalIgnoreCase)))
                weapons.Add(CopySystem("Weapon", donor, source, map));

            foreach (var weapon in weapons)
            {
                var magazine = Get(weapon, "AssociatedMagazine");
                if (magazine.Length > 0)
                {
                    if (!magazines.TryGetValue(magazine, out var target))
                    {
                        target = Unique(magazine);
                        magazines[magazine] = target;
                        if (donor.Read.Has(magazine))
                        {
                            Ini.CopySection(donor.Ini, magazine, target);
                            Ini.RemoveKey(target, "Collider");
                        }
                    }
                    Ini.Set(weapon, "AssociatedMagazine", target);
                }

                var sensors = Tokens(Get(weapon, "AssociatedSensors")).ToList();
                if (sensors.Count == 0) continue;
                // Same weapon already on board: wire the new one to the same fire control.
                var twin = SystemSections("Weapon").FirstOrDefault(s => !weapons.Contains(s)
                    && Get(s, "SystemName").Equals(Get(weapon, "SystemName"), StringComparison.OrdinalIgnoreCase)
                    && Get(s, "AssociatedSensors").Length > 0);
                if (twin != null)
                {
                    Ini.Set(weapon, "AssociatedSensors", Get(twin, "AssociatedSensors"));
                    continue;
                }
                var resolved = sensors.Select(s => ResolveSensor(donor, s, sensorMap, position)).Where(s => s != null).Distinct().ToList();
                if (resolved.Count > 0) Ini.Set(weapon, "AssociatedSensors", string.Join(",", resolved));
                else Ini.RemoveKey(weapon, "AssociatedSensors");
            }
        }

        /// <summary>Uses the target's own sensor of the same type; otherwise brings it along without a model.</summary>
        string ResolveSensor(ShipDoc donor, string source, Dictionary<string, string> sensorMap, float[] position)
        {
            if (sensorMap.TryGetValue(source, out var copied)) return copied;
            if (!donor.Read.Has(source)) return null;
            var systemName = donor.Get(source, "SystemName");
            var own = SystemSections("Sensor").FirstOrDefault(s => Get(s, "SystemName").Equals(systemName, StringComparison.OrdinalIgnoreCase));
            if (own == null)
            {
                own = NewSystem("Sensor");
                Ini.CopySection(donor.Ini, source, own);
                foreach (var key in new[] { "Collider", "Radar", "Antenna", "RestAngles" }) Ini.RemoveKey(own, key);
                Ini.Set(own, "Mount", "Dummy");
                Ini.Set(own, "MountPosition", Core.Ini.Vec(position[0], position[1], position[2]));
            }
            sensorMap[source] = own;
            return own;
        }

        string CopySystem(string type, ShipDoc donor, string source, Dictionary<string, string> map)
        {
            var target = NewSystem(type);
            Ini.CopySection(donor.Ini, source, target);
            foreach (var pair in Read.Keys(target).ToList())
            {
                var tokens = pair.Value.Split(',');
                if (!tokens.Any(t => map.ContainsKey(t.Trim()))) continue;
                Ini.Set(target, pair.Key, string.Join(",", tokens.Select(t => map.TryGetValue(t.Trim(), out var n) ? n : t)));
            }
            // The donor's damage colliders do not exist on this hull.
            Ini.RemoveKey(target, "Collider");
            return target;
        }

        /// <summary>Swaps only the visible model; mounting position and game systems stay.</summary>
        /// <returns>Names of the submodels whose model changed or was added.</returns>
        public List<string> ReplaceModel(string targetRoot, ShipDoc donor, string donorRoot)
        {
            var changed = new List<string>();
            var mine = Parts();
            var theirs = donor.Parts();
            void Walk(Part target, Part source)
            {
                SetModel(target.Name, donor, source.Name);
                changed.Add(target.Name);
                for (var i = 0; i < source.Children.Count; i++)
                {
                    var child = source.Children[i];
                    if (i < target.Children.Count)
                    {
                        var position = donor.Get(child.Name, "Position");
                        Ini.Set(target.Children[i].Name, "Position", position.Length > 0 ? position : "0,0,0");
                        Walk(target.Children[i], child);
                    }
                    else AddSubtree(child, target.Name);
                }
                foreach (var extra in target.Children.Skip(source.Children.Count))
                    Ini.Set(extra.Name, "IsVisible", "False");
            }
            void AddSubtree(Part source, string parent)
            {
                var name = Unique(source.Name);
                CopySubmodel(name, donor, source.Name, parent);
                changed.Add(name);
                foreach (var child in source.Children) AddSubtree(child, name);
            }
            Walk(mine[targetRoot], theirs[donorRoot]);
            return changed;
        }
    }

    public sealed class CatalogPart
    {
        public Source Source;
        public string Ship;
        public string ShipName;
        public string Root;
        public string Title;
        public string Kind;
        public string IniPath;
        public string SystemName = "";
        public string Key => Ship + "/" + Root;
        ShipDoc _doc;
        public ShipDoc Doc => _doc ?? (_doc = new ShipDoc(File.ReadAllText(IniPath)));
    }

    /// <summary>Every mountable part found on the ships of the given roots.</summary>
    public static class PartCatalog
    {
        static readonly Regex Structural = new Regex(
            "^(deck|undersides|trans|parts|crew|hullnumber|rudder|propeller|boats?|nav_lights|landing_lights|flag|emblem|shaft)",
            RegexOptions.IgnoreCase);

        /// <summary>
        /// With a cache file only ships that are new or changed since the last run are analysed again,
        /// which turns many seconds into a fraction of one.
        /// </summary>
        public static List<CatalogPart> Build(IReadOnlyList<Source> sources, string cacheFile = null)
        {
            var cache = Read(cacheFile);
            var written = new StringBuilder();
            var result = new List<CatalogPart>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var unit in UnitCatalog.List(sources, Domain.See))
            {
                var stamp = unit.IniPath + "\t" + File.GetLastWriteTimeUtc(unit.IniPath).Ticks;
                if (!cache.TryGetValue(stamp, out var found)) found = Analyse(unit.IniPath);
                written.Append("S\t").Append(stamp).Append('\n');
                foreach (var part in found)
                {
                    written.Append("P\t").Append(string.Join("\t", part)).Append('\n');
                    var (root, title, kind, system) = (part[0], part[1], part[2], part[3]);
                    // One entry per source and part name; a Mk 45 is a Mk 45 on every ship that carries it.
                    if (!seen.Add(unit.Source.Path + "|" + kind + "|" + title)) continue;
                    result.Add(new CatalogPart
                    {
                        Source = unit.Source,
                        Ship = unit.Id,
                        ShipName = unit.Name,
                        IniPath = unit.IniPath,
                        Root = root,
                        Title = title,
                        Kind = kind,
                        SystemName = system,
                    });
                }
            }
            if (cacheFile != null) Ini.Save(cacheFile, written.ToString());
            // What people come for first: armament and sensors, superstructure last.
            int Rank(string kind) => kind == "Waffe" ? 0 : kind == "Sensor" ? 1 : kind == "Waffenmodell" ? 2 : kind == "Aufbau" ? 3 : 4;
            return result.OrderBy(p => Rank(p.Kind)).ThenBy(p => p.Title, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.ShipName).ToList();
        }

        static Dictionary<string, List<string[]>> Read(string cacheFile)
        {
            var cache = new Dictionary<string, List<string[]>>();
            if (cacheFile == null || !File.Exists(cacheFile)) return cache;
            List<string[]> ship = null;
            foreach (var line in File.ReadLines(cacheFile))
            {
                var fields = line.Split('\t');
                if (fields[0] == "S" && fields.Length == 3) cache[fields[1] + "\t" + fields[2]] = ship = new List<string[]>();
                else if (fields[0] == "P" && fields.Length == 5) ship?.Add(new[] { fields[1], fields[2], fields[3], fields[4] });
            }
            return cache;
        }

        /// <summary>The mountable parts of one ship: root, title, kind, system name.</summary>
        static List<string[]> Analyse(string iniPath)
        {
            var doc = new ShipDoc(File.ReadAllText(iniPath));
            var parts = doc.Parts();
            var covered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var found = new List<string[]>();
            // Mounts carrying a system first, so their barrels and dishes are not listed on their own.
            var roots = parts.Values.Where(p => p.Kind == PartKind.Waffe || p.Kind == PartKind.Sensor)
                .Concat(parts.Values.Where(p => p.Parent.Length == 0 && !Structural.IsMatch(p.Name)));
            foreach (var part in roots)
            {
                if (covered.Contains(part.Name)) continue;
                if (doc.Get(part.Name, "Mesh").Length == 0) continue;
                foreach (var name in doc.Closure(part.Name)) covered.Add(name);

                // A mesh without a position of its own is modelled in its hull's coordinates (deck, boats,
                // flags): it only fits that ship. Turrets and radars are placed, so they travel.
                var hullBound = part.Position.All(v => v == 0f);
                var kind = part.Kind == PartKind.Waffe ? "Waffe"
                    : part.Kind == PartKind.Sensor ? "Sensor"
                    : hullBound ? "Rumpfteil"
                    : doc.Get(part.Name, "Type").Equals("Weapon", StringComparison.OrdinalIgnoreCase) ? "Waffenmodell"
                    : "Aufbau";
                var title = part.SystemName.Length > 0 ? part.SystemName : ShipDoc.Pretty(part.Name);
                found.Add(new[] { part.Name, title.Replace('\t', ' '), kind, part.SystemName.Replace('\t', ' ') });
            }
            return found;
        }
    }
}
