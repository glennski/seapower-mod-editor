using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using SeaPower.AircraftEditor;

namespace ModCreator.Core
{
    /// <summary>A content root the game reads: base game, local mod or workshop mod.</summary>
    public sealed class Source
    {
        public string Name;
        public string Path;
        public bool IsBase;
        public bool IsWorkshop;
        public string Folder => System.IO.Path.GetFileName(Path.TrimEnd('\\', '/'));
        public string Label => IsBase ? "Basisspiel" : IsWorkshop ? Name + " · Workshop-Mod" : Name + " · lokaler Mod";
    }

    public enum Domain { See, Luft, Land }

    public static class Domains
    {
        public static string Folder(Domain d) => d == Domain.See ? "vessels" : d == Domain.Luft ? "aircraft" : "land_units";
        public static string NamesFile(Domain d) => d == Domain.See ? "vessel_names" : d == Domain.Luft ? "aircraft_names" : "land_units_names";
        public static string CompanionSuffix(Domain d) => d == Domain.Luft ? "_squadrons" : "_variants";
    }

    public static class Ini
    {
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        public static RawIniDocument Load(string path) =>
            File.Exists(path) ? RawIniDocument.Parse(File.ReadAllText(path, Utf8)) : RawIniDocument.CreateEmpty();

        public static void Save(string path, RawIniDocument doc) => Save(path, doc.Serialize());

        public static void Save(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text, Utf8);
        }

        public static string Slug(string name)
        {
            var s = (name ?? "").Trim().ToLowerInvariant()
                .Replace("ä", "ae").Replace("ö", "oe").Replace("ü", "ue").Replace("ß", "ss");
            var sb = new StringBuilder();
            foreach (var c in s)
            {
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_') sb.Append(c);
                else if (sb.Length > 0 && sb[sb.Length - 1] != '-') sb.Append('-');
            }
            return sb.ToString().Trim('-');
        }

        public static float[] Vec(string value)
        {
            var result = new float[3];
            var parts = (value ?? "").Split(',');
            for (var i = 0; i < 3 && i < parts.Length; i++)
                float.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out result[i]);
            return result;
        }

        public static string Vec(float x, float y, float z) => string.Join(",",
            new[] { x, y, z }.Select(v => v.ToString("0.#####", CultureInfo.InvariantCulture)));
    }

    /// <summary>
    /// The game's RawIniDocument walks every line on every read, which freezes the game when hundreds of
    /// ships are analysed. This indexes a document once and again only after it changed.
    /// </summary>
    public sealed class IniIndex
    {
        static readonly List<KeyValuePair<string, string>> None = new List<KeyValuePair<string, string>>();
        readonly RawIniDocument _doc;
        int _version = -1;
        List<string> _sections;
        Dictionary<string, List<KeyValuePair<string, string>>> _keys;
        Dictionary<string, Dictionary<string, string>> _values;

        public IniIndex(RawIniDocument doc) => _doc = doc;

        void Refresh()
        {
            if (_version == _doc.Version) return;
            _version = _doc.Version;
            _sections = new List<string>();
            _keys = new Dictionary<string, List<KeyValuePair<string, string>>>(StringComparer.OrdinalIgnoreCase);
            _values = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in _doc.Lines)
            {
                if (line.Section == null) continue;
                if (!_keys.TryGetValue(line.Section, out var list))
                {
                    _keys[line.Section] = list = new List<KeyValuePair<string, string>>();
                    _values[line.Section] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    _sections.Add(line.Section);
                }
                if (line.Kind != RawIniDocument.LineKind.Key) continue;
                var value = line.Value;
                list.Add(new KeyValuePair<string, string>(line.Key, value));
                _values[line.Section][line.Key] = value;
            }
        }

        public IReadOnlyList<string> Sections { get { Refresh(); return _sections; } }
        public bool Has(string section) { Refresh(); return _keys.ContainsKey(section); }

        public IReadOnlyList<KeyValuePair<string, string>> Keys(string section)
        {
            Refresh();
            return _keys.TryGetValue(section, out var list) ? list : None;
        }

        public string Get(string section, string key)
        {
            Refresh();
            return _values.TryGetValue(section, out var values) && values.TryGetValue(key, out var value) ? value : null;
        }
    }

    public sealed class Unit
    {
        public string Id;
        public Domain Domain;
        public string Name;
        public string ClassName;
        public string Type;
        public string Nation;
        public Source Source;
        public string IniPath => Path.Combine(Source.Path, Domains.Folder(Domain), Id + ".ini");
    }

    /// <summary>Lists the units that the given roots provide. Later roots win, as in the game's load order.</summary>
    public static class UnitCatalog
    {
        static readonly string[] NotUnits = { "_squadrons", "_variants", "_names", "_names_ext", "shared_settings", "test" };

        public static List<Unit> List(IReadOnlyList<Source> sources, Domain domain)
        {
            var units = new Dictionary<string, Unit>(StringComparer.OrdinalIgnoreCase);
            var names = new Dictionary<string, (string cls, string type)>(StringComparer.OrdinalIgnoreCase);
            foreach (var source in sources)
            {
                var doc = new IniIndex(Ini.Load(Path.Combine(source.Path, "language_en", Domains.NamesFile(domain) + ".ini")));
                foreach (var section in doc.Sections)
                    names[section] = (doc.Get(section, "Default"), doc.Get(section, "Type"));

                var dir = Path.Combine(source.Path, Domains.Folder(domain));
                if (!Directory.Exists(dir)) continue;
                foreach (var file in Directory.GetFiles(dir, "*.ini"))
                {
                    var id = Path.GetFileNameWithoutExtension(file);
                    if (NotUnits.Any(s => id.EndsWith(s, StringComparison.OrdinalIgnoreCase))) continue;
                    units[id] = new Unit { Id = id, Domain = domain, Source = source };
                }
            }

            foreach (var unit in units.Values)
            {
                names.TryGetValue(unit.Id, out var n);
                var cls = (n.cls ?? "").Split(',');
                var type = (n.type ?? "").Split(',');
                unit.ClassName = cls[0].Trim().Length > 0 ? cls[0].Trim() : unit.Id;
                unit.Name = cls.Length > 1 && cls[1].Trim().Length > 0 ? cls[1].Trim() : unit.ClassName;
                unit.Type = type.Length > 1 ? type[1].Trim() : type[0].Trim();
                unit.Nation = NationOf(unit);
            }
            return units.Values.OrderBy(u => u.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        static string NationOf(Unit unit)
        {
            var path = unit.IniPath.Substring(0, unit.IniPath.Length - 4) + Domains.CompanionSuffix(unit.Domain) + ".ini";
            if (File.Exists(path))
                foreach (var line in File.ReadLines(path))
                    if (line.StartsWith("Nation=", StringComparison.OrdinalIgnoreCase))
                        return line.Substring(7).Trim();
            var prefix = unit.Id.Split('_')[0];
            return prefix.Length <= 4 ? prefix.ToUpperInvariant() : "";
        }
    }

    public sealed class UnitRecord
    {
        public string Id;
        public Domain Domain;
        public string Name;
        public string Template;
        public string TemplateName;
        public string TemplateSource;
        public int Revision;
        public List<string> AddedParts = new List<string>();
        public List<string> Dependencies = new List<string>();
        public string RelativeIni => Domains.Folder(Domain) + "/" + Id + ".ini";
    }

    /// <summary>A local mod folder in StreamingAssets. Editor bookkeeping lives in its modcreator.ini.</summary>
    public sealed class ModProject
    {
        public string Path;
        public string Name;
        public string Description = "";
        public string GameVersion = "";
        public string Folder => System.IO.Path.GetFileName(Path);
        string InfoPath => System.IO.Path.Combine(Path, "_info.ini");
        string StatePath => System.IO.Path.Combine(Path, "modcreator.ini");

        static readonly string[] Reserved = { "original", "user", "EntityScenes", "_modcreator" };

        public static List<ModProject> ListLocal(string streamingAssets) =>
            Directory.GetDirectories(streamingAssets)
                .Where(d => !Reserved.Contains(System.IO.Path.GetFileName(d), StringComparer.OrdinalIgnoreCase))
                .Where(d => File.Exists(System.IO.Path.Combine(d, "_info.ini")))
                .Select(Open)
                .OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

        public static ModProject Open(string path)
        {
            var mod = new ModProject { Path = path };
            var doc = Ini.Load(mod.InfoPath);
            mod.Name = doc.Get("Language_en", "Name") ?? mod.Folder;
            mod.Description = doc.Get("Language_en", "Description") ?? "";
            mod.GameVersion = doc.Get("Compatibility", "ApproximateVersion")
                              ?? doc.Get("Compatibility", "ExactVersion")
                              ?? doc.Get("Compatibility", "GreaterThanEqualToVersion") ?? "";
            return mod;
        }

        /// <returns>null if the name can be used, otherwise the reason it cannot.</returns>
        public static string Validate(string streamingAssets, string name)
        {
            var folder = Ini.Slug(name);
            if (folder.Length == 0) return "Gib einen Mod-Namen ein.";
            if (Reserved.Contains(folder, StringComparer.OrdinalIgnoreCase)) return "Dieser Ordnername ist reserviert.";
            if (Directory.Exists(System.IO.Path.Combine(streamingAssets, folder))) return "Den Ordner „" + folder + "“ gibt es schon.";
            return null;
        }

        public static ModProject Create(string streamingAssets, string name, string gameVersion)
        {
            var error = Validate(streamingAssets, name);
            if (error != null) throw new InvalidOperationException(error);
            var mod = new ModProject
            {
                Path = System.IO.Path.Combine(streamingAssets, Ini.Slug(name)),
                Name = name.Trim(),
                GameVersion = gameVersion,
            };
            mod.SaveInfo();
            return mod;
        }

        public void SaveInfo()
        {
            var doc = Ini.Load(InfoPath);
            doc.Set("Language_en", "Name", Name);
            doc.Set("Language_en", "Description", Description.Replace("\r", " ").Replace("\n", " "));
            // A second language block would shadow the edit for players of that language.
            if (doc.HasSection("Language_de"))
            {
                doc.Set("Language_de", "Name", Name);
                doc.Set("Language_de", "Description", Description.Replace("\r", " ").Replace("\n", " "));
            }
            if (GameVersion.Length > 0) doc.Set("Compatibility", "ApproximateVersion", GameVersion);
            Ini.Save(InfoPath, doc);
        }

        public List<UnitRecord> Units()
        {
            var state = Ini.Load(StatePath);
            var result = new List<UnitRecord>();
            foreach (Domain domain in Enum.GetValues(typeof(Domain)))
            {
                var dir = System.IO.Path.Combine(Path, Domains.Folder(domain));
                if (!Directory.Exists(dir)) continue;
                var names = Ini.Load(System.IO.Path.Combine(Path, "language_en", Domains.NamesFile(domain) + ".ini"));
                foreach (var unit in UnitCatalog.List(new[] { new Source { Name = Name, Path = Path } }, domain))
                {
                    var id = unit.Id;
                    var record = new UnitRecord
                    {
                        Id = id,
                        Domain = domain,
                        Name = state.Get(id, "Name") ?? names.Get(id, "Default")?.Split(',')[0] ?? id,
                        Template = state.Get(id, "Template") ?? "",
                        TemplateName = state.Get(id, "TemplateName") ?? "",
                        TemplateSource = state.Get(id, "TemplateSource") ?? "",
                        AddedParts = Split(state.Get(id, "AddedParts")),
                        Dependencies = Split(state.Get(id, "Dependencies")),
                    };
                    int.TryParse(state.Get(id, "Revision"), out record.Revision);
                    result.Add(record);
                }
            }
            return result;
        }

        static List<string> Split(string value) =>
            (value ?? "").Split(',').Select(s => s.Trim()).Where(s => s.Length > 0).ToList();

        public void SaveRecord(UnitRecord r)
        {
            var state = Ini.Load(StatePath);
            state.Set(r.Id, "Name", r.Name);
            state.Set(r.Id, "Template", r.Template);
            state.Set(r.Id, "TemplateName", r.TemplateName);
            state.Set(r.Id, "TemplateSource", r.TemplateSource);
            state.Set(r.Id, "Revision", r.Revision.ToString(CultureInfo.InvariantCulture));
            state.Set(r.Id, "AddedParts", string.Join(",", r.AddedParts));
            state.Set(r.Id, "Dependencies", string.Join(",", r.Dependencies));
            Ini.Save(StatePath, state);
        }

        public string SuggestUnitId(Unit template)
        {
            var last = template.Id.Split('_').Last();
            var id = Ini.Slug(Folder).Replace('-', '_') + "_" + last;
            var candidate = id;
            for (var i = 2; File.Exists(System.IO.Path.Combine(Path, Domains.Folder(template.Domain), candidate + ".ini")); i++)
                candidate = id + "_" + i;
            return candidate;
        }

        public string ValidateUnitId(string id, IEnumerable<Unit> existing)
        {
            if (string.IsNullOrEmpty(id)) return "Gib eine Einheit-ID ein.";
            if (id.Any(c => !(c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '_' || c == '-')))
                return "Nur Kleinbuchstaben, Ziffern, _ und -.";
            if (existing.Any(u => string.Equals(u.Id, id, StringComparison.OrdinalIgnoreCase))) return "Diese ID gibt es schon.";
            return null;
        }

        /// <summary>Copies the template's definition files under the new ID. Models and parts stay referenced.</summary>
        public UnitRecord CreateUnit(Unit template, IReadOnlyList<Source> sources, string id, string name)
        {
            var folder = Domains.Folder(template.Domain);
            var suffix = Domains.CompanionSuffix(template.Domain);
            Ini.Save(System.IO.Path.Combine(Path, folder, id + ".ini"), File.ReadAllText(template.IniPath));

            var companion = Winning(sources, folder + "/" + template.Id + suffix + ".ini");
            if (companion != null)
                Ini.Save(System.IO.Path.Combine(Path, folder, id + suffix + ".ini"), File.ReadAllText(companion));

            var namesRelative = "language_en/" + Domains.NamesFile(template.Domain) + ".ini";
            var namesPath = System.IO.Path.Combine(Path, namesRelative);
            var names = Ini.Load(namesPath);
            var source = sources.Reverse()
                .Select(s => Ini.Load(System.IO.Path.Combine(s.Path, namesRelative)))
                .FirstOrDefault(d => d.HasSection(template.Id));
            if (source != null) names.CopySection(source, template.Id, id);
            var shortName = name.Replace(",", " ").Trim();
            names.Set(id, "Default", shortName + "," + shortName);
            names.Set(id, "Variant1", shortName + "," + shortName);
            Ini.Save(namesPath, names);

            var record = new UnitRecord
            {
                Id = id,
                Domain = template.Domain,
                Name = shortName,
                Template = template.Id,
                TemplateName = template.ClassName,
                TemplateSource = template.Source.IsBase ? "Basisspiel" : template.Source.Name,
            };
            if (!template.Source.IsBase && template.Source.Path != Path) record.Dependencies.Add(template.Source.Folder);
            SaveRecord(record);
            return record;
        }

        public static string Winning(IReadOnlyList<Source> sources, string relative) =>
            sources.Reverse().Select(s => System.IO.Path.Combine(s.Path, relative)).FirstOrDefault(File.Exists);
    }
}
