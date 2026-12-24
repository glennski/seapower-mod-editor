using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ModCreator.Core;
using Noesis;
using Grid = Noesis.Grid;

namespace ModCreator.Ui
{
    /// <summary>The dialogs that open over the game's main menu.</summary>
    static class MenuScreens
    {
        static Grid _root;

        static void Present(FrameworkElement dialog)
        {
            _root = new Grid();
            _root.Children.Add(dialog);
            App.Show(_root);
        }

        public static void Overlay(FrameworkElement dialog) => _root?.Children.Add(dialog);

        public static void CloseOverlay()
        {
            if (_root != null && _root.Children.Count > 1) _root.Children.RemoveAt(_root.Children.Count - 1);
        }

        public static void Error(string message) => Overlay(Kit.Dialog(520, "Das hat nicht geklappt", "", Kit.Text(message, wrap: true),
            Kit.Button("Schließen", CloseOverlay)));

        static Border Box(string caption, params UIElement[] content)
        {
            var stack = Kit.Stack(content);
            stack.Children.Insert(0, Kit.Text(caption, 13, Kit.Muted).At(0, 0, 0, 8));
            return Kit.Surface(stack, Kit.Input, 16);
        }

        // ---------- 05 start ----------

        public static void Start() => Start(null);

        static void Start(string selected)
        {
            var mods = ModProject.ListLocal(App.StreamingAssets);
            var mod = mods.FirstOrDefault(m => m.Folder == selected) ?? mods.FirstOrDefault();

            var list = new StackPanel();
            foreach (var m in mods)
            {
                var folder = m.Folder;
                list.Children.Add(Kit.Button(Kit.Split(m.Name, "Lokal"), () => Start(folder), m == mod ? "RowOn" : "Row").At(0, 0, 0, 4));
            }
            if (mods.Count == 0) list.Children.Add(Kit.Note("Noch keine lokale Mod in StreamingAssets."));
            var listBox = Box("LOKALE MODS", Kit.Scroll(list));
            listBox.Height = 320;

            var details = new StackPanel();
            if (mod != null)
            {
                var units = mod.Units();
                details.Children.Add(Kit.Title(mod.Name));
                details.Children.Add(Kit.Note(Summary(units)).At(0, 8));
                details.Children.Add(Kit.Rule());
                details.Children.Add(Kit.Text("SPIELVERSION · " + (mod.GameVersion.Length > 0 ? mod.GameVersion : "–"), 13, Kit.Muted));
                details.Children.Add(Kit.Text("Ordner · StreamingAssets/" + mod.Folder + "/").At(0, 12, 0, 16));
                var data = Kit.Button("Mod-Daten", () => Mod(mod, 1));
                data.HorizontalAlignment = HorizontalAlignment.Left;
                details.Children.Add(data);
            }

            Present(Kit.Dialog(1000, "Mod Creator", "Lokalen Mod zur Bearbeitung öffnen oder eine neue Mod anlegen.",
                Kit.Columns((368, listBox), (12, null), (-1, Kit.Surface(details, Kit.Input))),
                Kit.Button("Zurück", App.ShowMainMenu),
                Kit.Button("Neue Mod", NewMod),
                Kit.Button("Mod öffnen", () => Mod(mod, 0), "Primary", mod != null)));
        }

        static string Summary(List<UnitRecord> units)
        {
            if (units.Count == 0) return "Noch keine Einheiten";
            var parts = units.GroupBy(u => u.Domain).Select(g => g.Count() + " " + Noun(g.Key, g.Count()));
            return "Eigenes Projekt · " + string.Join(", ", parts);
        }

        static string Noun(Domain domain, int count) =>
            (domain == Domain.See ? "Seeeinheit" : domain == Domain.Luft ? "Lufteinheit" : "Landeinheit") + (count == 1 ? "" : "en");

        // ---------- 03 new mod ----------

        static void NewMod()
        {
            var name = "";
            var path = Kit.Note("StreamingAssets/…/");
            var create = Kit.Button("Mod anlegen", () => App.Run(() =>
            {
                var mod = ModProject.Create(App.StreamingAssets, name, App.GameVersion);
                App.Enable(mod);
                Mod(mod, 1, created: true);
            }), "Primary", false);
            var box = Kit.Box("", value =>
            {
                name = value;
                var error = ModProject.Validate(App.StreamingAssets, value);
                create.IsEnabled = error == null;
                path.Text = value.Length > 0 && error != null ? error : "StreamingAssets/" + Ini.Slug(value) + "/";
            }, 240);
            box.HorizontalAlignment = HorizontalAlignment.Left;

            Overlay(Kit.Dialog(590, "Neue Mod", "Der Projektname bestimmt den vorgeschlagenen Mod-Ordner.",
                Kit.Stack(Kit.Rule(), Kit.Caption("Mod-Name"), box.At(0, 4, 0, 8), path, Kit.Rule()),
                Kit.Button("Abbrechen", CloseOverlay), create));
            box.Focus();
        }

        // ---------- 06 / 07 mod ----------

        public static void Mod(ModProject mod, int tab, bool created = false)
        {
            var units = mod.Units();
            // Start reading the part catalog early, so the Werft finds it ready.
            Werft.Editor.Prebuild(mod);
            var tabs = new List<string> { "Einheiten", "Mod-Daten" };
            if (units.Count > 0) tabs.Add("Systeme");
            var strip = Kit.Tabs(tabs, tab, i => App.Run(() => Mod(mod, i, created)));

            var subtitle = created && units.Count == 0 ? "Lokale Mod angelegt · " + mod.Name + " hat noch keine Einheiten"
                : tab == 1 ? "Lokale Mod · " + (units.Count == 0 ? "noch keine Einheit im Projekt" : units.Count == 1 ? "eine Einheit im Projekt" : units.Count + " Einheiten im Projekt")
                : units.Count == 0 ? "Diese Mod hat noch keine Einheiten"
                : string.Join(", ", units.GroupBy(u => u.Domain).Select(g => g.Count() + " " + Noun(g.Key, g.Count()))) + " in dieser Mod";

            if (tab == 2)
            {
                SystemScreens.Open(mod, strip);
                return;
            }

            if (tab == 1)
            {
                var name = Kit.Box(mod.Name, v => mod.Name = v, 215);
                var version = Kit.Box(mod.GameVersion, v => mod.GameVersion = v, 215);
                var description = Kit.Box(mod.Description, v => mod.Description = v);
                description.Height = 140;
                description.TextWrapping = TextWrapping.Wrap;
                Present(Kit.Dialog(1000, mod.Name, subtitle,
                    Kit.Stack(strip, Kit.Rule(),
                        Kit.Across(12, Kit.Stack(Kit.Caption("Anzeigename"), name), Kit.Stack(Kit.Caption("Spielversion"), version)),
                        Kit.Caption("Beschreibung"), description,
                        Kit.Note("Datei · StreamingAssets/" + mod.Folder + "/_info.ini").At(0, 12),
                        Kit.Rule()),
                    Kit.Button("Mod-Auswahl", () => App.Run(() => Start(mod.Folder))),
                    Kit.Button("Speichern & weiter", () => App.Run(() =>
                    {
                        if (mod.Name.Trim().Length == 0) { Error("Der Anzeigename darf nicht leer sein."); return; }
                        mod.SaveInfo();
                        App.Refresh();
                        Mod(mod, 0);
                    }), "Primary")));
                return;
            }

            FrameworkElement body;
            var add = Kit.Button("Einheit hinzufügen", () => App.Run(() => Templates(mod, Domain.See)), "Primary");
            if (units.Count == 0)
            {
                body = Box("EINHEITEN · 0",
                    Kit.Text("Diese Mod hat noch keine Einheiten", 18).At(0, 24, 0, 8),
                    Kit.Note("Wähle eine Vorlage aus dem Basisspiel oder einem vorhandenen Mod.").At(0, 0, 0, 24));
            }
            else
            {
                var list = new StackPanel();
                foreach (var group in units.GroupBy(u => u.Domain))
                {
                    var domain = group.Key.ToString();
                    list.Children.Add(Kit.Text(domain.ToUpperInvariant() + " · " + group.Count() + (group.Count() == 1 ? " EINHEIT" : " EINHEITEN"), 13, Kit.Muted).At(0, 8, 0, 8));
                    foreach (var unit in group)
                    {
                        list.Children.Add(Kit.Button(Kit.Split(unit.Name, domain), () => App.Run(() => Werft.Editor.Open(mod, unit)), "RowOn"));
                        var origin = unit.TemplateSource == "Basisspiel" ? "Vorlage aus dem Basisspiel"
                            : unit.TemplateSource.Length > 0 ? "Vorlage aus " + unit.TemplateSource : "Eigene Definition";
                        list.Children.Add(Kit.Note((unit.TemplateName.Length > 0 ? unit.TemplateName + " · " : "") + origin).At(0, 8, 0, 8));
                    }
                }
                var scroll = Kit.Scroll(list);
                scroll.MaxHeight = 360;
                body = Kit.Surface(scroll, Kit.Input);
            }
            Present(Kit.Dialog(1000, mod.Name, subtitle, Kit.Stack(strip, Kit.Rule(), body),
                Kit.Button("Mod-Auswahl", () => App.Run(() => Start(mod.Folder))), add));
        }

        // ---------- 08 template ----------

        static string TypeName(string type)
        {
            switch (type)
            {
                case "Destroyer": return "Zerstörer";
                case "Cruiser": return "Kreuzer";
                case "Frigate": return "Fregatte";
                case "Corvette": return "Korvette";
                case "Aircraft Carrier": return "Flugzeugträger";
                case "Submarine": return "U-Boot";
                default: return type;
            }
        }

        public static void Templates(ModProject mod, Domain domain, string selected = null, string search = "")
        {
            var sources = App.Sources(mod);
            var all = UnitCatalog.List(sources.Where(s => s.Path != mod.Path).ToList(), domain);
            var current = all.FirstOrDefault(u => u.Id == selected) ?? all.FirstOrDefault(u => u.Id == "usn_ddg_kidd") ?? all.FirstOrDefault();

            var list = new StackPanel();
            var caption = Kit.Caption("Vorlagen");
            var image = new Image { Height = 220, Stretch = Stretch.Uniform };
            var name = Kit.Title("");
            var line = Kit.Note("");
            var id = Kit.Text("");
            Button use = null, material = null;
            var rows = new Dictionary<Unit, Button>();

            void Select(Unit unit)
            {
                current = unit;
                foreach (var pair in rows) pair.Value.Style = Kit.Button("", null, pair.Key == unit ? "RowOn" : "Row").Style;
                use.IsEnabled = unit != null;
                Werft.Renders.CancelPreviews();
                image.Source = null;
                if (unit != null) Werft.Renders.Preview(image, unit);
                material.IsEnabled = unit != null;
                name.Text = unit == null ? "" : unit.ClassName;
                line.Text = unit == null ? "" : TypeName(unit.Type) + " · " + unit.Source.Name + " · " + unit.Nation;
                id.Text = unit == null ? "" : "Einheit-ID · " + unit.Id;
            }

            void Filter(string text)
            {
                search = text;
                var hits = all.Where(u => text.Length == 0
                    || u.ClassName.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0
                    || u.Name.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0
                    || u.Id.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0
                    || u.Source.Name.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                list.Children.Clear();
                rows.Clear();
                caption.Text = text.Length == 0 ? "Vorlagen" : hits.Count == 0 ? "Keine Treffer für „" + text + "“" : hits.Count + " Treffer";
                if (hits.Count == 0) list.Children.Add(Kit.Note("Prüfe die Schreibweise oder leere die Suche."));
                foreach (var unit in hits)
                {
                    var u = unit;
                    var row = Kit.Button(Kit.Split(u.ClassName, TypeName(u.Type)), () => App.Run(() => Select(u)), "Row").At(0, 0, 0, 4);
                    rows[u] = row;
                    list.Children.Add(row);
                }
                Select(hits.Contains(current) ? current : hits.FirstOrDefault());
            }

            use = Kit.Button("Vorlage verwenden", () => App.Run(() => Create(mod, current, sources)), "Primary");
            material = Kit.Button("Material ansehen", () => App.Run(() =>
            {
                var unit = current;
                if (unit != null) Werft.Renders.Inspect(mod, unit, dialog => { CloseOverlay(); Overlay(dialog); }, CloseOverlay, () => Select(unit));
            }));
            var box = Kit.Box(search, v => App.Run(() => Filter(v)));
            var clear = Kit.Button("×", () => box.Text = "", "Ghost");

            var scroll = Kit.Scroll(list);
            scroll.Height = 330;
            var left = Kit.Stack(Kit.Caption("Einheiten suchen"), Kit.Columns((-1, box), (0, clear)),
                Kit.Note("Name oder Einheit-ID"), caption, scroll);
            var right = Kit.Stack(Kit.Surface(image, "#192535", 0), name.At(0, 16), line.At(0, 8), id.At(0, 8),
                Kit.Across(0, material).At(0, 8));

            var domains = new[] { Domain.See, Domain.Luft, Domain.Land };
            var head = Kit.Columns(
                (0, Kit.Tabs(new[] { "See", "Luft", "Land" }, (int)domain, i => App.Run(() => Templates(mod, domains[i])))),
                (-1, Kit.Text("Quellen · Basisspiel und aktive Mods", 13, Kit.Muted).At(12, 14)));

            Present(Kit.Dialog(1120, "Einheit hinzufügen", mod.Name + " · Vorlage auswählen",
                Kit.Stack(head, Kit.Rule(), Kit.Columns((400, left), (24, null), (-1, right))),
                Kit.Button("Zurück", () => App.Run(() => Mod(mod, 0))), use));
            Filter(search);
        }

        // ---------- 09 create ----------

        public static void Create(ModProject mod, Unit template, List<Source> sources)
        {
            if (template == null) return;
            var id = mod.SuggestUnitId(template);
            var name = template.Name + " · " + mod.Name;
            var existing = UnitCatalog.List(sources, template.Domain);
            var file = Kit.Text("");
            var hint = Kit.Note("Die ID wird aus Mod und Vorlage vorgeschlagen.");
            Button create = null;

            void Validate()
            {
                var error = mod.ValidateUnitId(id, existing) ?? (name.Trim().Length == 0 ? "Gib einen Anzeigenamen ein." : null);
                create.IsEnabled = error == null;
                hint.Text = error ?? "Die ID wird aus Mod und Vorlage vorgeschlagen.";
                file.Text = Domains.Folder(template.Domain) + "/" + id + ".ini";
            }

            create = Kit.Button("Anlegen & öffnen", () => App.Run(() =>
            {
                var unit = mod.CreateUnit(template, sources, id, name);
                App.Enable(mod);
                Werft.Editor.Open(mod, unit);
            }), "Primary");

            var left = Box("EIGENE EINHEIT",
                Kit.Caption("Anzeigename"), Kit.Box(name, v => { name = v; Validate(); }, 240).At(0, 4),
                Kit.Caption("Einheit-ID"), Kit.Box(id, v => { id = v; Validate(); }, 240).At(0, 4, 0, 8),
                hint);
            var right = Box("WIRD ANGELEGT", file,
                Kit.Text(template.Domain == Domain.Luft ? "Staffeln und Namenseintrag"
                    : template.Domain == Domain.See ? "Schiffsvarianten und Namenseintrag" : "Varianten und Namenseintrag").At(0, 8),
                Kit.Rule(),
                Kit.Note(template.Source.IsBase ? "Grundspiel-Modell und Teile bleiben referenziert."
                    : "Modell und Teile bleiben referenziert. " + template.Source.Name + " wird als Abhängigkeit geführt."));

            Present(Kit.Dialog(1040, "Einheit anlegen", mod.Name + " · " + template.Domain + " · Vorlage " + template.ClassName,
                Kit.Stack(Kit.Rule(), Kit.Columns((-1, left), (12, null), (-1, right))),
                Kit.Button("Zurück zur Vorlage", () => App.Run(() => Templates(mod, template.Domain, template.Id))),
                create));
            Validate();
        }
    }
}
