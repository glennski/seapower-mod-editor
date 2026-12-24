using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SeaPower.AircraftEditor;

namespace ModCreator.Core
{
    /// <summary>One section of a systems/*.ini file.</summary>
    public sealed class SystemEntry
    {
        public string Id;
        public string File;      // "modules"
        public string Type;
        public Source Source;
        public readonly List<KeyValuePair<string, string>> Values = new List<KeyValuePair<string, string>>();
        public string Value(string key) => Values.FirstOrDefault(v => v.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Value;
        public string Relative => "systems/" + File + ".ini";
    }

    public static class SystemCatalog
    {
        public static readonly (string File, string Label)[] Categories =
        {
            ("modules", "Module"), ("sensors", "Sensoren"), ("weapons", "Waffen"),
            ("combatsystems", "Gefechtssysteme"), ("cargo", "Ladung"), ("logistics", "Logistik"),
        };

        public static string Label(string file) =>
            Categories.FirstOrDefault(c => c.File == file).Label ?? file;

        public static List<SystemEntry> Load(IReadOnlyList<Source> sources)
        {
            var result = new List<SystemEntry>();
            foreach (var source in sources)
                foreach (var category in Categories)
                {
                    var path = Path.Combine(source.Path, "systems", category.File + ".ini");
                    if (!System.IO.File.Exists(path)) continue;
                    var doc = new IniIndex(Ini.Load(path));
                    var groups = Groups(path);
                    foreach (var section in doc.Sections)
                    {
                        var entry = new SystemEntry { Id = section, File = category.File, Source = source };
                        entry.Values.AddRange(doc.Keys(section));
                        // Banner lines like [---- Radars ----] are sections without keys.
                        if (entry.Values.Count == 0) continue;
                        groups.TryGetValue(section, out var group);
                        entry.Type = entry.Value("Type")?.Trim() ?? group ?? Label(category.File);
                        result.Add(entry);
                    }
                }
            return result;
        }

        /// <summary>Sections without a Type key are grouped by the heading above them in the file.</summary>
        static Dictionary<string, string> Groups(string path)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string group = null;
            var blank = true;
            foreach (var raw in System.IO.File.ReadLines(path))
            {
                var line = raw.Trim();
                if (line.StartsWith("["))
                {
                    var name = line.Substring(1, Math.Max(0, line.LastIndexOf(']') - 1));
                    if (name.Contains("---") || name.Contains("===")) group = name.Trim(' ', '-', '=');
                    else result[name] = group;
                }
                else if (blank && line.StartsWith("#") && line.Trim('#', ' ', '-', '=').Length > 0) group = line.Trim('#', ' ', '-', '=');
                blank = line.Length == 0;
            }
            return result;
        }

        static string FilePath(ModProject mod, string file) => Path.Combine(mod.Path, "systems", file + ".ini");

        public static string SuggestId(ModProject mod, SystemEntry template, ICollection<SystemEntry> all)
        {
            var baseId = Ini.Slug(mod.Folder).Split('-')[0] + "_" + Snake(template.Id);
            var id = baseId;
            for (var i = 2; all.Any(e => e.Id.Equals(id, StringComparison.OrdinalIgnoreCase)); i++) id = baseId + "_" + i;
            return id;
        }

        static string Snake(string s)
        {
            var spaced = System.Text.RegularExpressions.Regex.Replace(s, "(?<=[a-z0-9])(?=[A-Z])", "_");
            return Ini.Slug(spaced).Replace('-', '_');
        }

        /// <summary>Writes the draft section (with all its values) into the mod's systems file.</summary>
        public static void Save(ModProject mod, SystemEntry draft, IDictionary<string, string> adoptedFrom)
        {
            var path = FilePath(mod, draft.File);
            var doc = Ini.Load(path);
            doc.RemoveSection(draft.Id);
            doc.AddSection(draft.Id);
            foreach (var pair in draft.Values)
                doc.Set(draft.Id, pair.Key, pair.Value);
            Ini.Save(path, doc);

            var statePath = Path.Combine(mod.Path, "modcreator.ini");
            var state = Ini.Load(statePath);
            foreach (var pair in adoptedFrom)
                state.Set("System " + draft.Id, pair.Key, pair.Value);
            Ini.Save(statePath, state);
        }
    }
}
