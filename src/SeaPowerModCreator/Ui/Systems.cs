using System;
using System.Collections.Generic;
using System.Linq;
using ModCreator.Core;
using Noesis;
using Grid = Noesis.Grid;

namespace ModCreator.Ui
{
    /// <summary>System catalog, copy into the mod, and the comparison with definitions of the same kind.</summary>
    static class SystemScreens
    {
        static readonly Dictionary<string, string> German = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "FlightDeck", "Flugdeck" }, { "Airfield", "Flugplatz" }, { "Cable", "Fangseil" }, { "Bridge", "Brücke" },
            { "Integrity", "Strukturpunkte" }, { "ScalesWithDisplacement", "Mit Verdrängung skalieren" },
            { "AlwaysRepairable", "Immer reparierbar" }, { "FireProbability", "Brandwahrscheinlichkeit" },
            { "ExplosionProbability", "Explosionswahrscheinlichkeit" }, { "ExplosionPower", "Explosionsstärke" },
            { "Type", "Typ" }, { "FlightDeck Systems", "Flugdeckmodul" }, { "NumberOfAttachments", "Anzahl Aufnahmen" },
        };

        static string Name(string id) => German.TryGetValue(id, out var name) ? name : ShipDoc.Pretty(id);

        static ModProject _mod;
        static StackPanel _tabs;
        static List<SystemEntry> _all;
        static string _search = "", _category = "modules", _source;
        static SystemEntry _selected;

        public static void Open(ModProject mod, StackPanel tabs)
        {
            _mod = mod;
            _tabs = tabs;
            Reload();
            Catalog();
        }

        static void Reload()
        {
            _all = SystemCatalog.Load(App.Sources(_mod));
            _selected = null;
        }

        static void Screen(string title, string subtitle, FrameworkElement body, FrameworkElement left, FrameworkElement right)
        {
            var header = Kit.Stack(Kit.Text(_mod.Name.ToUpperInvariant(), 13, Kit.Muted), Kit.Title(title), Kit.Note(subtitle)).At(32, 20, 32, 12);
            var footer = Kit.Columns((0, left), (-1, null), (0, right)).At(32, 12, 32, 24);
            var content = Kit.Rows((0, header), (-1, Kit.Surface(body, Kit.Bar, 24, null)), (0, footer));
            var panel = Kit.Surface(content, Kit.PanelBg, 0);
            panel.Margin = new Thickness(120, 60, 120, 60);
            var root = new Grid();
            root.Children.Add(panel);
            App.Show(root);
            _root = root;
        }

        static Grid _root;

        static void Choose(string title, IEnumerable<(string label, string value)> options, Action<string> pick)
        {
            var list = new StackPanel();
            Grid overlay = null;
            foreach (var (label, value) in options)
            {
                var v = value;
                list.Children.Add(Kit.Button(label, () => App.Run(() => { _root.Children.Remove(overlay); pick(v); }), "Row").At(0, 0, 0, 4));
            }
            var scroll = Kit.Scroll(list);
            scroll.MaxHeight = 500;
            overlay = Kit.Dialog(420, title, "", scroll, Kit.Button("Abbrechen", () => _root.Children.Remove(overlay)));
            _root.Children.Add(overlay);
        }

        static Grid Row(params (float width, string text, string color)[] cells) =>
            Kit.Columns(cells.Select(c => (c.width, (FrameworkElement)Kit.Text(c.text, 13, c.color))).ToArray());

        static StackPanel TwoLine(string top, string bottom, string bottomColor = Kit.Muted) =>
            Kit.Stack(Kit.Text(top), Kit.Text(bottom, 13, bottomColor));

        // ---------- 37 catalog ----------

        static void Catalog()
        {
            var rows = new StackPanel();
            var detail = new StackPanel();

            void Detail()
            {
                detail.Children.Clear();
                if (_selected == null) { detail.Children.Add(Kit.Note("Kein System gefunden.")); return; }
                var own = _selected.Source.Path == _mod.Path;
                detail.Children.Add(Kit.Title(Name(_selected.Id)));
                foreach (var (label, value) in new[] { ("Quelle", _selected.Source.Name), ("Datei", _selected.Relative), ("Abschnitt", "[" + _selected.Id + "]") })
                {
                    detail.Children.Add(Kit.Caption(label));
                    detail.Children.Add(Kit.Text(value));
                }
                detail.Children.Add(Kit.Note(own ? "Eigenes System dieses Projekts." : "Die Kopie erhält eine eigene ID im Projekt.").At(0, 16, 0, 12));
                var action = own
                    ? Kit.Button("Bearbeiten", () => App.Run(() => Edit(_selected, _selected, true)), "Primary")
                    : Kit.Button("Als neues System kopieren", () => App.Run(() => Copy(_selected)), "Primary");
                action.HorizontalAlignment = HorizontalAlignment.Left;
                detail.Children.Add(action);
            }

            void List()
            {
                var hits = _all.Where(e => (_category == null || e.File == _category)
                    && (_source == null || e.Source.Name == _source)
                    && (_search.Length == 0 || e.Id.IndexOf(_search, StringComparison.OrdinalIgnoreCase) >= 0
                        || Name(e.Id).IndexOf(_search, StringComparison.OrdinalIgnoreCase) >= 0))
                    .ToList();
                if (!hits.Contains(_selected)) _selected = hits.FirstOrDefault();
                rows.Children.Clear();
                // ponytail: at most 100 rows at once, the search narrows the rest
                foreach (var entry in hits.Take(100))
                {
                    var e = entry;
                    var cells = Kit.Columns((-2, TwoLine(Name(e.Id), e.Id, Kit.Fg)), (-1.3f, Kit.Text(Name(e.Type), 13)), (-1, Kit.Text(e.Source.Name, 13)));
                    rows.Children.Add(Kit.Button(cells, () => App.Run(() => { _selected = e; List(); }), e == _selected ? "RowOn" : "Row").At(0, 0, 0, 4));
                }
                if (hits.Count > 100) rows.Children.Add(Kit.Note((hits.Count - 100) + " weitere – Suche eingrenzen."));
                Detail();
            }

            var search = Kit.Box(_search, v => App.Run(() => { _search = v; List(); }), 420);
            var category = Kit.Button(_category == null ? "Alle Kategorien" : SystemCatalog.Label(_category), () => Choose("Kategorie",
                new[] { ("Alle Kategorien", (string)null) }.Concat(SystemCatalog.Categories.Select(c => (c.Label, c.File))),
                v => { _category = v; Catalog(); }));
            var source = Kit.Button(_source ?? "Alle Quellen", () => Choose("Quelle",
                new[] { ("Alle Quellen", (string)null) }.Concat(_all.Select(e => e.Source.Name).Distinct().Select(n => (n, n))),
                v => { _source = v; Catalog(); }));

            var head = Row((-2, "System", Kit.Muted), (-1.3f, "Typ", Kit.Muted), (-1, "Quelle", Kit.Muted)).At(12, 0, 12, 8);
            var scroll = Kit.Scroll(rows);
            var table = Kit.Surface(Kit.Rows((0, head), (-1, scroll)), Kit.PanelBg, 8);
            var body = Kit.Rows(
                (0, Kit.Across(12, search, category, source).At(0, 0, 0, 16)),
                (-1, Kit.Columns((-1.7f, table), (16, null), (-1, Kit.Surface(detail, Kit.PanelBg)))));
            var tabs = _tabs;
            var footer = Kit.Across(12, Kit.Button("Zum Projekt", () => App.Run(() => MenuScreens.Mod(_mod, 0))), tabs);
            Screen("Systeme", "Eigene Systeme verwalten und Definitionen aus Basisspiel oder Mods übernehmen", body, footer, null);
            List();
        }

        // ---------- 38-40 edit ----------

        static SystemEntry _draft, _template;
        static readonly Dictionary<string, string> _origin = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static bool _saved;
        static string _field;

        static void Copy(SystemEntry template)
        {
            var draft = new SystemEntry
            {
                Id = SystemCatalog.SuggestId(_mod, template, _all),
                File = template.File,
                Type = template.Type,
                Source = new Source { Name = _mod.Name, Path = _mod.Path },
            };
            draft.Values.AddRange(template.Values);
            Edit(draft, template, false);
        }

        static void Edit(SystemEntry draft, SystemEntry template, bool saved)
        {
            _draft = new SystemEntry { Id = draft.Id, File = draft.File, Type = draft.Type, Source = draft.Source };
            _draft.Values.AddRange(draft.Values);
            _template = template;
            _origin.Clear();
            _saved = saved;
            _field = _draft.Values.FirstOrDefault().Key;
            Editor();
        }

        static void SetValue(string key, string value)
        {
            var i = _draft.Values.FindIndex(v => v.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
            var pair = new KeyValuePair<string, string>(key, value);
            if (i >= 0) _draft.Values[i] = pair;
            else _draft.Values.Add(pair);
            _saved = false;
        }

        static void Editor()
        {
            // Up to two definitions of the same kind, the ones that fill the most gaps first.
            var siblings = _all
                .Where(e => e.File == _template.File && e.Type == _template.Type && e.Id != _template.Id && e.Id != _draft.Id)
                .OrderByDescending(e => e.Values.Count(v => _draft.Value(v.Key) == null))
                .ThenByDescending(e => e.Values.Count(v => _draft.Value(v.Key) != null))
                .Take(2).ToList();
            var keys = _draft.Values.Select(v => v.Key)
                .Concat(siblings.SelectMany(s => s.Values.Select(v => v.Key)))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (_field == null || !keys.Contains(_field, StringComparer.OrdinalIgnoreCase)) _field = keys.FirstOrDefault();

            var own = new StackPanel();
            foreach (var key in keys)
            {
                var k = key;
                var value = _draft.Value(k);
                var from = _origin.TryGetValue(k, out var o) ? "Aus " + Name(o) + " übernommen"
                    : value == null ? "Fehlt in der Definition"
                    : value == _template.Value(k) ? "Aus der Vorlage" : "Geändert";
                var cells = Kit.Columns((-1.6f, TwoLine(Name(k), k)), (-1, Kit.Text(value ?? "—")), (-1.2f, Kit.Text(from, 13, Kit.Muted)));
                var row = Kit.Button(cells, () => { _field = k; App.Run(Editor); }, "Row").At(0, 0, 0, 4);
                if (k.Equals(_field, StringComparison.OrdinalIgnoreCase)) row.BorderBrush = Kit.Brush(Kit.Muted);
                own.Children.Add(row);
            }

            var controls = new StackPanel();
            if (_origin.Count > 0) controls.Children.Add(Kit.Note(_origin.Count + (_origin.Count == 1 ? " Feld" : " Felder") + " ergänzt · Herkunft protokolliert"));
            var current = _draft.Value(_field);
            if (current == null) controls.Children.Add(Kit.Note("Standardwert und Wirkung fehlender Felder sind hier unbekannt.").At(0, 8));
            if (current != null)
            {
                var isBool = current.Trim().Equals("True", StringComparison.OrdinalIgnoreCase) || current.Trim().Equals("False", StringComparison.OrdinalIgnoreCase);
                if (isBool)
                    controls.Children.Add(Kit.Across(8,
                        Kit.Button("True", () => { SetValue(_field, "True"); App.Run(Editor); }, current.Trim() == "True" ? "Primary" : "Plain"),
                        Kit.Button("False", () => { SetValue(_field, "False"); App.Run(Editor); }, current.Trim() == "False" ? "Primary" : "Plain"),
                        Kit.Note(Name(_field)).At(0, 12)).At(0, 8));
                else
                {
                    var status = Kit.Text("", 13, Kit.Muted);
                    var box = Kit.Box(current, v => { SetValue(_field, v); status.Text = "Geändert · noch nicht gespeichert"; }, 260);
                    controls.Children.Add(Kit.Stack(Kit.Caption(Name(_field)), Kit.Across(12, box, status)).At(0, 8));
                }
            }
            if (_saved)
            {
                controls.Children.Add(Kit.Text("Gespeichert als [" + _draft.Id + "]", 13, Kit.Muted).At(0, 12));
                controls.Children.Add(Kit.Note("Spielprüfung offen. Die Kopie ist noch keiner Einheit zugewiesen.").At(0, 8));
            }

            var compare = new StackPanel();
            compare.Children.Add(Kit.Title(Name(_template.Type) + " vergleichen"));
            compare.Children.Add(Kit.Note(_template.Source.Name + " · " + _template.Relative).At(0, 4, 0, 12));
            var columns = new List<SystemEntry> { _draft };
            columns.AddRange(siblings);
            var head = new List<(float, string, string)> { (-1.5f, "Feld", Kit.Muted), (-1, Name(_template.Id), Kit.Muted) };
            head.AddRange(siblings.Select(s => (-1f, Name(s.Id), Kit.Muted)));
            compare.Children.Add(Row(head.ToArray()).At(12, 0, 12, 8));
            foreach (var key in keys)
            {
                var cells = new List<(float, string, string)> { (-1.5f, key, Kit.Fg), (-1, _template.Value(key) ?? "—", Kit.Muted) };
                cells.AddRange(siblings.Select(s => (-1f, s.Value(key) ?? "—", Kit.Fg)));
                var line = Kit.Surface(Row(cells.ToArray()), key.Equals(_field, StringComparison.OrdinalIgnoreCase) ? Kit.ButtonBg : Kit.Input, 10, null);
                compare.Children.Add(line.At(0, 0, 0, 4));
            }
            compare.Children.Add(Kit.Note(siblings.Count == 0 ? "Keine weitere Definition dieses Typs." : "— · Feld fehlt in dieser Definition").At(0, 8, 0, 12));

            var donor = siblings.FirstOrDefault(s => s.Value(_field) != null);
            FrameworkElement adopt = null;
            if (_saved) adopt = Kit.Note("Nächster Schritt: Zuordnung und Spieltest");
            else if (_origin.ContainsKey(_field ?? ""))
                adopt = Kit.Button("Übernahme rückgängig", () =>
                {
                    _draft.Values.RemoveAll(v => v.Key.Equals(_field, StringComparison.OrdinalIgnoreCase));
                    _origin.Remove(_field);
                    App.Run(Editor);
                });
            else if (_field != null && _draft.Value(_field) == null && donor != null)
                adopt = Kit.Button(donor.Value(_field) + " aus " + Name(donor.Id) + " übernehmen", () =>
                {
                    SetValue(_field, donor.Value(_field));
                    _origin[_field] = donor.Id;
                    App.Run(Editor);
                }, "Primary");
            if (adopt != null)
            {
                adopt.HorizontalAlignment = HorizontalAlignment.Left;
                compare.Children.Add(adopt);
            }

            var info = Kit.Surface(Kit.Columns(
                (-1, Kit.Stack(Kit.Text("System-ID", 13, Kit.Muted), Kit.Text(_draft.Id))),
                (-1, Kit.Stack(Kit.Text("Zieldatei", 13, Kit.Muted), Kit.Text(_draft.Relative))),
                (-1, Kit.Stack(Kit.Text("Status", 13, Kit.Muted), Kit.Text(_saved ? "Gespeichert · Spielprüfung offen" : "Entwurf · ungespeichert")))), Kit.PanelBg);
            var left = Kit.Surface(Kit.Scroll(Kit.Stack(Kit.Title("Eigene Werte").At(0, 0, 0, 12), own, controls)), Kit.PanelBg);
            var right = Kit.Surface(Kit.Scroll(compare), Kit.PanelBg);
            var body = Kit.Rows((0, info.At(0, 0, 0, 16)), (-1, Kit.Columns((-1.25f, left), (12, null), (-1, right))));

            var back = Kit.Button("Zum Systemkatalog", () => App.Run(() => { Reload(); Catalog(); }));
            var next = _saved
                ? Kit.Button("Zum Projekt", () => App.Run(() => MenuScreens.Mod(_mod, 0)), "Primary")
                : Kit.Button("Kopie speichern", () => App.Run(() =>
                {
                    SystemCatalog.Save(_mod, _draft, _origin);
                    App.Enable(_mod);
                    _all = SystemCatalog.Load(App.Sources(_mod));
                    _saved = true;
                    Editor();
                }), "Primary");
            Screen("System bearbeiten", Name(_template.Id) + " · Eigene Kopie", body, back, next);
        }
    }
}
