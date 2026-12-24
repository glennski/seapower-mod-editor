using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Task = System.Threading.Tasks.Task;
using System.IO;
using System.Linq;
using ModCreator.Core;
using ModCreator.Ui;
using Noesis;
using SeaPower;
using SeaPower.AircraftEditor;
using UnityEngine;
using Grid = Noesis.Grid;
using Vector3 = UnityEngine.Vector3;
using Quaternion = UnityEngine.Quaternion;
using Transform = UnityEngine.Transform;
using Renderer = UnityEngine.Renderer;
using Path = System.IO.Path;

namespace ModCreator.Werft
{
    /// <summary>Screens 11-30: tree, 3D view, part catalog, inspector, save.</summary>
    static class Editor
    {
        enum Tool { Select, Move, Rotate }

        sealed class Placement
        {
            public CatalogPart Part;     // null until a card is chosen while replacing
            public string Replaces;      // the part whose model gets swapped
            public bool Fixed;
            public bool Valid;
            public string Parent = "";
            public float[] Position = new float[3];
            public float[] Rotation = new float[3];
            public string Target = "";
            public GameObject Ghost;
        }

        public static ModProject Mod { get; private set; }
        public static UnitRecord Unit { get; private set; }
        static ShipDoc _doc;
        static string _savedText;
        static List<Source> _sources;
        static Task<List<CatalogPart>> _catalogTask;
        static string _catalogKey;
        static bool _catalogShown;
        static Dictionary<string, string> _shipNames;

        static string _selected;
        static Tool _tool = Tool.Move;
        static Placement _placing;
        static string _search = "", _hint = "", _change = "";
        static int _tab;
        static string _card;
        static readonly HashSet<string> Collapsed = new HashSet<string>();
        static readonly List<(string part, string parent, string source)> Installed = new List<(string, string, string)>();

        static TransformGizmo _gizmo;
        static StageOverlay _overlay;
        static Vector3 _mouseDown;

        // screen regions that keep the mouse away from the 3D view
        static readonly List<FrameworkElement> Panels = new List<FrameworkElement>();
        static Grid _screen, _dialogs;
        static ContentControl _top, _left, _toolbar, _inspector, _catalogPanel, _status;
        static TextBlock _viewTitle, _viewMode, _viewHint, _marker;

        static bool Dirty => _doc != null && _doc.Text != _savedText;
        static string FilePath => Path.Combine(Mod.Path, Unit.RelativeIni);

        // ---------- session ----------

        public static void Open(ModProject mod, UnitRecord unit) => Sandbox.Open(() =>
        {
            Mod = mod;
            Unit = unit;
            _sources = App.Sources(mod);
            Prebuild(mod);
            _doc = new ShipDoc(File.ReadAllText(FilePath));
            _savedText = _doc.Text;
            _selected = null;
            _placing = null;
            _change = "";
            _hint = "";
            _card = null;
            Installed.Clear();
            Collapsed.Clear();
            Testbecken.Forget(unit.Id);
            Show();
        });

        /// <summary>Builds the editor screen and spawns the unit with the unsaved changes.</summary>
        public static void Show()
        {
            EnsureTools();
            EditorStaging.Mount();
            EditorStaging.Write(Unit.RelativeIni, _doc.Text);
            Sandbox.OnTick = () => App.Run(Tick);
            Sandbox.OnLateTick = () => App.Run(LateTick);
            Sandbox.OnEscape = Escape;
            Sandbox.OnStatus = message => { _hint = message; if (_viewHint != null) _viewHint.Text = message; };
            BuildScreen();
            if (Sandbox.Spawn(Unit.Id, Unit.Domain, keepCamera: false) == null)
                Sandbox.Status("Die Einheit konnte nicht gespawnt werden. Details stehen im Player.log.");
            Refresh();
        }

        static void EnsureTools()
        {
            if (_gizmo != null) return;
            var host = new GameObject("ModCreatorTools");
            _overlay = host.AddComponent<StageOverlay>();
            _gizmo = host.AddComponent<TransformGizmo>();
        }

        static void BuildScreen()
        {
            Panels.Clear();
            ContentControl Region() => new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
            _top = Region(); _left = Region(); _toolbar = Region(); _inspector = Region(); _catalogPanel = Region(); _status = Region();

            _viewTitle = Kit.Text("", 13);
            _viewMode = Kit.Text("PERSPEKTIVE  /  LOKAL", 13);
            _viewMode.HorizontalAlignment = HorizontalAlignment.Right;
            // Text blocks stretch over their cell and then count as "mouse over UI", which blocks the camera.
            _viewTitle.HorizontalAlignment = HorizontalAlignment.Left;
            _viewTitle.VerticalAlignment = _viewMode.VerticalAlignment = VerticalAlignment.Top;
            _viewHint = Kit.Text(_hint, 13);
            var hintBox = Kit.Surface(_viewHint, Kit.Bar, 8);
            hintBox.VerticalAlignment = VerticalAlignment.Bottom;
            hintBox.Margin = new Thickness(16);
            _marker = Kit.Text("", 13);
            _markerBox = Kit.Surface(_marker, Kit.Bar, 8);
            _markerBox.HorizontalAlignment = HorizontalAlignment.Right;
            _markerBox.VerticalAlignment = VerticalAlignment.Top;
            _markerBox.Margin = new Thickness(0, 44, 16, 0);

            var view = new Grid();
            view.Children.Add(_viewTitle.At(16, 14));
            view.Children.Add(_viewMode.At(0, 14, 16));
            view.Children.Add(_markerBox);
            view.Children.Add(hintBox);

            var center = Kit.Rows((48, _toolbar), (-1, view), (218, _catalogPanel));
            var middle = Kit.Columns((292, _left), (8, null), (-1, center), (8, null), (312, _inspector));
            _screen = new Grid();
            _screen.Children.Add(Kit.Rows((60, _top), (-1, middle), (34, _status)));
            _dialogs = new Grid();
            _screen.Children.Add(_dialogs);
            Panels.AddRange(new FrameworkElement[] { _top, _left, _toolbar, _inspector, _catalogPanel, _status, hintBox });
            Sandbox.Show(_screen);
        }

        static Border _markerBox;

        static void Refresh()
        {
            if (_screen == null || Unit == null) return;
            TopBar();
            Hierarchy();
            Toolbar();
            Inspector();
            Catalog();
            StatusBar();
            _viewTitle.Text = Unit.Name;
            _viewHint.Text = _hint.Length > 0 ? _hint : "Achse ziehen, numerisch eingeben oder ein Teil aus dem Katalog platzieren.";
            var marker = _placing == null ? "" : _placing.Valid ? _placing.Target : _placing.Part == null ? "Teil im Katalog wählen" : "Kein gültiger Einbaupunkt";
            _marker.Text = marker;
            _markerBox.Visibility = marker.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            _markerBox.BorderBrush = Kit.Brush(_placing != null && !_placing.Valid ? Kit.Accent : Kit.Outline);
            UpdateTarget();
        }

        static void TopBar()
        {
            var saved = !Dirty && Unit.Revision > 0;
            var right = Kit.Across(12,
                Kit.Button("Rückgängig", () => App.Run(Undo), "Ghost", _doc.CanUndo && _placing == null),
                Kit.Button("Wiederholen", () => App.Run(Redo), "Ghost", _doc.CanRedo && _placing == null),
                saved
                    ? Kit.Button("Testbecken öffnen", () => App.Run(Testbecken.Open), "Primary", _placing == null)
                    : Kit.Button("Speichern & testen", () => App.Run(SaveDialog), "Ghost", _placing == null));
            var left = Kit.Across(12, Kit.Button("Projekt", () => App.Run(Leave)), Kit.Text(Mod.Name + "  /  " + Unit.Name, 18).At(0, 10));
            _top.Content = Kit.Surface(Kit.Columns((0, left), (-1, null), (0, right)), Kit.Bar, 8);
        }

        static void StatusBar()
        {
            var state = _placing != null
                ? (_placing.Valid ? "Vorschau · Einbau noch nicht bestätigt" : "Vorschau · kein Einbaupunkt")
                : Dirty ? "Ungespeichert · " + _change
                : Unit.Revision > 0 ? "Gespeichert · Dateistand " + Unit.Revision.ToString("00")
                : "Lokaler Mod · Editoransicht";
            _status.Content = Kit.Surface(Kit.Columns(
                (-1, Kit.Text(Unit.RelativeIni, 13, Kit.Muted)),
                (0, Kit.Text(state, 13)),
                (-1, null)), Kit.Bar, 8);
        }

        // ---------- hierarchy ----------

        static void Hierarchy()
        {
            var parts = _doc.Parts();
            var tree = new StackPanel();

            void Row(string key, string label, string type, int depth, bool hasChildren, bool selectable)
            {
                var chevron = hasChildren ? (Collapsed.Contains(key) ? "▸ " : "▾ ") : "   ";
                var row = Kit.Button(Kit.Split(chevron + label, type, depth * 14), () => App.Run(() =>
                {
                    if (selectable && _selected != key) { Select(key); return; }
                    if (hasChildren && !Collapsed.Remove(key)) Collapsed.Add(key);
                    Refresh();
                }), selectable && key == _selected ? "RowOn" : "Row");
                row.Padding = new Thickness(8, 0, 8, 0);
                tree.Children.Add(row.At(0, 0, 0, 3));
            }

            void Walk(Part part, int depth)
            {
                Row(part.Name, part.Label, part.Kind.ToString(), depth, part.Children.Count > 0, true);
                if (!Collapsed.Contains(part.Name))
                    foreach (var child in part.Children) Walk(child, depth + 1);
            }

            Row("#unit", Unit.Name, "Einheit", 0, true, false);
            if (!Collapsed.Contains("#unit"))
            {
                Row("#hull", "Rumpf", "Mesh", 1, true, false);
                if (!Collapsed.Contains("#hull"))
                    foreach (var part in parts.Values.Where(p => p.Parent.Length == 0)) Walk(part, 2);
                var colliders = _doc.Ini.GetKeys("Colliders").Count(k => k.Key.StartsWith("MeshCollider") || k.Key.StartsWith("Collider"));
                Row("#colliders", "Collider", colliders.ToString(), 1, false, false);
            }

            var units = Mod.Units();
            var chooser = Kit.Button(Unit.Name + " auswählen  ▾", () => App.Run(() =>
            {
                var list = new StackPanel();
                foreach (var unit in units)
                {
                    var u = unit;
                    list.Children.Add(Kit.Button(u.Name, () => App.Run(() => { CloseDialog(); if (u.Id != Unit.Id) Guard(() => Open(Mod, u)); }), u.Id == Unit.Id ? "RowOn" : "Row").At(0, 0, 0, 4));
                }
                Dialog(Kit.Dialog(420, "Einheiten in dieser Mod", Mod.Name, Kit.Scroll(list), Kit.Button("Abbrechen", CloseDialog)));
            }));

            var head = Kit.Stack(Kit.Title("Hierarchie"), Kit.Note("Einheiten in dieser Mod").At(0, 8, 0, 8), chooser, Kit.Rule(),
                Kit.Text("TEILEBAUM", 13, Kit.Muted).At(0, 0, 0, 8));
            var foot = Kit.Stack(Kit.Rule(), Kit.Note("Auswahl im Baum und am Modell ist gekoppelt."));
            _left.Content = Kit.Surface(Kit.Rows((0, head), (-1, Kit.Scroll(tree)), (0, foot)), Kit.PanelBg, 12);
        }

        static void Select(string name)
        {
            if (_placing != null) return;
            _selected = name;
            var parts = _doc.Parts();
            // Make the row visible when the part was picked in the 3D view.
            for (var p = parts.TryGetValue(name ?? "", out var part) ? part.Parent : ""; p.Length > 0; p = parts[p].Parent)
                Collapsed.Remove(p);
            Refresh();
        }

        // ---------- toolbar, inspector ----------

        static void Toolbar()
        {
            var tabs = Kit.Tabs(new[] { "Auswahl", "Verschieben", "Drehen" }, (int)_tool, i => App.Run(() =>
            {
                _tool = (Tool)i;
                _hint = _tool == Tool.Rotate ? "Drehring ziehen oder Winkel im Inspektor eingeben." : "";
                Refresh();
            }));
            _toolbar.Content = Kit.Surface(Kit.Across(12, tabs, Kit.Text("Koordinaten: Lokal", 13, Kit.Muted).At(0, 14)), Kit.PanelBg, 0);
        }

        static string SourceOf(string part)
        {
            var folder = _doc.Get(part, "ResourcesMeshFolder").TrimEnd('/', '\\');
            if (folder.Length == 0) return Unit.TemplateName + " · " + Unit.TemplateSource;
            var ship = folder.Split('/', '\\').Last();
            if (_shipNames == null)
                _shipNames = UnitCatalog.List(_sources, Domain.See).ToDictionary(u => u.Id, u => u.Name + " · " + u.Source.Name, StringComparer.OrdinalIgnoreCase);
            return _shipNames.TryGetValue(ship, out var name) ? name : ship;
        }

        static void Inspector()
        {
            var panel = new StackPanel();
            panel.Children.Add(Kit.Title("Inspektor"));
            var parts = _doc.Parts();
            Part part = null;
            if (_selected != null) parts.TryGetValue(_selected, out part);

            if (_placing != null) PlacementInspector(panel, parts);
            else if (part == null)
                panel.Children.Add(Kit.Note("Wähle ein Teil im Baum oder am Modell.").At(0, 16));
            else
            {
                var mesh = _doc.Get(part.Name, "Mesh");
                panel.Children.Add(Kit.Note("Ausgewähltes Teil").At(0, 8));
                panel.Children.Add(Kit.Text(part.Label, 18).At(0, 4));
                panel.Children.Add(Kit.Note(mesh.Length > 0 ? mesh : "Ohne eigenes Modell").At(0, 4));
                Transforms(panel, part.Position, part.Rotation, (position, rotation) =>
                {
                    _doc.Checkpoint();
                    _doc.SetTransform(part.Name, position, rotation);
                    _change = "Position geändert";
                    ApplyTransform(part.Name, position, rotation);
                    Refresh();
                });
                Fact(panel, "ÜBERGEORDNET", part.Parent.Length > 0 ? parts[part.Parent].Label : "Rumpf");
                Fact(panel, "QUELLE", SourceOf(part.Name));
                Fact(panel, "SPIELSYSTEM", part.SystemName.Length > 0 ? part.SystemName : "–");
                panel.Children.Add(Kit.Note(part.Children.Count > 0 ? "Kinder übernehmen die Ausrichtung." : "Geometrie und Spielsystem sind getrennt.").At(0, 12));
                var replace = Kit.Button("Teil ersetzen", () => App.Run(() => Begin(null, part.Name)), "Plain", mesh.Length > 0);
                replace.HorizontalAlignment = HorizontalAlignment.Left;
                panel.Children.Add(replace.At(0, 8));
            }
            _inspector.Content = Kit.Surface(Kit.Scroll(panel), Kit.PanelBg, 12);
        }

        static void Fact(StackPanel panel, string caption, string value)
        {
            panel.Children.Add(Kit.Text(caption, 13, Kit.Muted).At(0, 10));
            panel.Children.Add(Kit.Text(value, 15, Kit.Fg, true));
        }

        static void Transforms(StackPanel panel, float[] position, float[] rotation, Action<float[], float[]> commit)
        {
            panel.Children.Add(Kit.Rule());
            panel.Children.Add(Kit.Text("TRANSFORMIEREN", 13, Kit.Muted));

            Grid Fields(float[] values, int decimals, string suffix, Action<float[]> changed)
            {
                var colors = new[] { "#E5776B", "#7FD37F", "#6EA8FF" };
                var cells = new (float, FrameworkElement)[3];
                for (var i = 0; i < 3; i++)
                {
                    var index = i;
                    var shown = Kit.Number(values[i], decimals) + suffix;
                    var box = Kit.Box(shown);
                    void Commit()
                    {
                        if (box.Text == shown || !Kit.TryNumber(box.Text, out var value)) return;
                        var next = (float[])values.Clone();
                        next[index] = value;
                        App.Run(() => changed(next));
                    }
                    box.LostFocus += (o, e) => Commit();
                    box.KeyDown += (o, e) => { if (e.Key == Key.Return || e.Key == Key.Enter) Commit(); };
                    cells[i] = (-1, Kit.Stack(Kit.Text("XYZ".Substring(i, 1), 13, colors[i]), box).At(0, 0, 4));
                }
                return Kit.Columns(cells);
            }

            panel.Children.Add(Kit.Caption("POSITION · X / Y / Z"));
            panel.Children.Add(Fields(position, 3, "", p => commit(p, rotation)));
            panel.Children.Add(Kit.Caption("DREHUNG · X / Y / Z"));
            panel.Children.Add(Fields(rotation, 1, "°", r => commit(position, r)));
            panel.Children.Add(Kit.Rule());
        }

        static void PlacementInspector(StackPanel panel, Dictionary<string, Part> parts)
        {
            var replacing = _placing.Replaces != null;
            var part = _placing.Part;
            panel.Children.Add(Kit.Note(replacing ? "Modellaustausch" : "Platzierung prüfen").At(0, 8));
            panel.Children.Add(Kit.Text(replacing ? parts[_placing.Replaces].Label : part.Title, 18).At(0, 4));
            panel.Children.Add(Kit.Note(part == null ? "Wähle das neue Modell im Katalog."
                : replacing ? "Modellvorschau · " + part.Title
                : _placing.Valid ? "Vorschau · " + _placing.Target : "Einbaupunkt wählen").At(0, 4));
            Transforms(panel, _placing.Position, _placing.Rotation, (position, rotation) =>
            {
                _placing.Position = position;
                _placing.Rotation = rotation;
                _placing.Fixed = true;
                MoveGhost();
                Refresh();
            });
            var parent = _placing.Parent.Length > 0 && parts.TryGetValue(_placing.Parent, out var p) ? p.Label : "Rumpf";
            Fact(panel, "ÜBERGEORDNET", parent);
            if (part != null)
            {
                Fact(panel, "QUELLE", part.ShipName + " · " + part.Source.Name);
                Fact(panel, "SPIELSYSTEM", replacing ? (parts[_placing.Replaces].SystemName.Length > 0 ? parts[_placing.Replaces].SystemName + " (bleibt)" : "–")
                    : part.SystemName.Length > 0 ? part.SystemName : "–");
                if (replacing) panel.Children.Add(Kit.Note("Die Montageposition bleibt erhalten.").At(0, 12));
                if (!part.Source.IsBase && part.Source.Path != Mod.Path)
                    panel.Children.Add(Kit.Note(part.Source.Name + " wird als Abhängigkeit geführt.").At(0, 12));
            }
            var confirm = Kit.Button(replacing ? "Modell ersetzen" : "Teil einfügen", () => App.Run(Confirm), "Primary", part != null && _placing.Valid);
            var cancel = Kit.Button("Abbrechen", () => App.Run(() => { EndPlacement(); Refresh(); }));
            confirm.HorizontalAlignment = cancel.HorizontalAlignment = HorizontalAlignment.Left;
            panel.Children.Add(confirm.At(0, 12));
            panel.Children.Add(cancel.At(0, 8));
        }

        // ---------- catalog ----------

        /// <summary>Reading every ship takes seconds, so it runs beside the game and is kept between sessions.</summary>
        public static void Prebuild(ModProject mod)
        {
            var sources = App.Sources(mod);
            var key = string.Join("|", sources.Select(s => s.Path));
            if (_catalogTask != null && key == _catalogKey && !_catalogTask.IsFaulted) return;
            _catalogKey = key;
            // ponytail: rebuilt only when the set of sources changes; a restart picks up edited ship files.
            var cache = System.IO.Path.Combine(Application.persistentDataPath, "modcreator", "catalog2.tsv");
            _catalogTask = Task.Run(() =>
            {
                var watch = Stopwatch.StartNew();
                var parts = PartCatalog.Build(sources, cache);
                Plugin.Log.LogInfo($"Werft: catalog of {parts.Count} parts read in {watch.Elapsed.TotalSeconds:F1} s (in the background)");
                return parts;
            });
        }

        static readonly List<CatalogPart> NoParts = new List<CatalogPart>();
        static List<CatalogPart> Parts => _catalogTask?.Status == TaskStatus.RanToCompletion ? _catalogTask.Result : NoParts;

        static void Catalog()
        {
            _catalogShown = _catalogTask.IsCompleted;
            var cards = new StackPanel { Orientation = Orientation.Horizontal };
            var material = Kit.Button("Material ansehen", () => App.Run(() =>
            {
                var part = Parts.FirstOrDefault(p => p.Key == _card);
                if (part != null) Renders.Inspect(Mod, part, dialog => { CloseDialog(); Dialog(dialog); }, CloseDialog, Catalog);
            }));

            void Fill()
            {
                cards.Children.Clear();
                Renders.CancelPreviews();
                var hits = Parts.Where(p => _tab == 0 || (_tab == 1) == p.Source.IsBase)
                    .Where(p => _search.Length == 0 || (p.Title + " " + p.ShipName + " " + p.Ship + " " + p.Root).IndexOf(_search, StringComparison.OrdinalIgnoreCase) >= 0)
                    .ToList();
                // ponytail: 40 cards at once, the search narrows the rest
                material.IsEnabled = hits.Take(40).Any(p => p.Key == _card);
                foreach (var part in hits.Take(40))
                {
                    var p = part;
                    var label = Kit.Stack(Kit.Text(p.Title), Kit.Text(p.ShipName + " · " + p.Source.Name, 13, Kit.Muted), Kit.Text(p.Kind == "Rumpfteil" ? "Rumpfteil · passt nur zu diesem Schiff" : p.Kind, 13));
                    // The picture arrives later if it is not cached yet; its place is kept so nothing jumps.
                    var picture = new Image { Width = 64, Height = 48, Stretch = Stretch.Uniform };
                    Renders.Preview(picture, p);
                    var body = Kit.Columns((64, picture), (8, null), (-1, label));
                    var card = Kit.Button(body,
                        () => App.Run(() => Choose(p)), _card == p.Key ? "CardOn" : "Card");
                    card.Width = 250;
                    // Dragging a card onto the ship starts the placement directly.
                    card.PreviewMouseLeftButtonDown += (o, e) => App.Run(() =>
                    {
                        _card = p.Key;
                        _dragCard = p;
                        _mouseDown = Input.mousePosition;
                    });
                    cards.Children.Add(card.At(0, 0, 12));
                }
                if (hits.Count == 0) cards.Children.Add(Kit.Note(_catalogTask.IsFaulted ? "Katalog nicht lesbar: " + _catalogTask.Exception.InnerException.Message
                    : _catalogShown ? "Keine Teile gefunden." : "Teilekatalog wird gelesen …").At(0, 24));
                if (hits.Count > 40) cards.Children.Add(Kit.Note((hits.Count - 40) + " weitere – Suche eingrenzen.").At(0, 24));
            }

            var search = Kit.Box(_search, v => App.Run(() => { _search = v; Fill(); }), 220);
            var head = Kit.Across(16,
                Kit.Text("Teilekatalog", 18).At(0, 22),
                Kit.Stack(Kit.Text("Katalog durchsuchen · Teilname oder ID", 13, Kit.Muted), search),
                Kit.Tabs(new[] { "Alle Quellen", "Basisspiel", "Mods" }, _tab, i => App.Run(() => { _tab = i; Catalog(); })).At(0, 16));
            var action = _placing != null
                ? Kit.Button("Zurück zum Katalog", () => App.Run(() => { EndPlacement(); Refresh(); }))
                : Kit.Button("Platzieren", () => App.Run(() =>
                {
                    var part = Parts.FirstOrDefault(p => p.Key == _card);
                    if (part != null) Begin(part, null);
                }), "Primary", _card != null);
            var note = Kit.Note(_placing != null ? "Ziel auswählen und Teil übernehmen." : "Teil ziehen oder Platzieren klicken.").At(0, 12);
            _catalogPanel.Content = Kit.Surface(Kit.Rows(
                (0, head),
                (-1, Kit.Scroll(cards, horizontal: true).At(0, 8)),
                (0, Kit.Columns((-1, note), (0, Kit.Across(8, material, action))))), Kit.PanelBg, 12);
            Fill();
        }

        static CatalogPart _dragCard;

        static void Choose(CatalogPart part)
        {
            _card = part.Key;
            if (_placing != null && _placing.Replaces != null) Preview(part);
            else if (_placing != null) Begin(part, null);
            else Refresh();
        }

        // ---------- placement ----------

        static void Begin(CatalogPart part, string replaces)
        {
            EndPlacement();
            _placing = new Placement { Part = part, Replaces = replaces };
            if (replaces != null)
            {
                var target = _doc.Parts()[replaces];
                _placing.Position = (float[])target.Position.Clone();
                _placing.Rotation = (float[])target.Rotation.Clone();
                _placing.Parent = target.Parent;
                _placing.Target = target.Label + " · vorhandene Montage";
                _placing.Fixed = true;
                _hint = "Das neue Modell übernimmt den Einbaupunkt.";
            }
            else _hint = "Zieh das Teil an den markierten Montagepunkt.";
            if (part != null) Preview(part);
            Refresh();
        }

        static void Preview(CatalogPart part)
        {
            _placing.Part = part;
            if (_placing.Ghost != null) UnityEngine.Object.Destroy(_placing.Ghost);
            _placing.Ghost = Renders.Build(part.Doc, part.Root);
            if (_placing.Replaces != null)
            {
                _placing.Valid = true;
                SetVisible(_placing.Replaces, false);
            }
            MoveGhost();
            Refresh();
        }

        static void EndPlacement()
        {
            if (_placing == null) return;
            if (_placing.Ghost != null) UnityEngine.Object.Destroy(_placing.Ghost);
            if (_placing.Replaces != null) SetVisible(_placing.Replaces, true);
            _placing = null;
            _hint = "";
        }

        /// <summary>The transform that submodel positions without a Parent are relative to.</summary>
        static Transform HullFrame()
        {
            var parts = _doc.Parts();
            foreach (var part in parts.Values.Where(p => p.Parent.Length == 0))
            {
                var t = Find(part.Name);
                if (t != null && t.parent != null) return t.parent;
            }
            return Sandbox.Unit.transform;
        }

        static Transform Find(string name)
        {
            if (Sandbox.Unit == null || name == null) return null;
            return Sandbox.Unit._obp._objectsDictionary.TryGetValue(name, out var go) && go != null ? go.transform : null;
        }

        static void SetVisible(string part, bool visible)
        {
            var t = Find(part);
            if (t == null) return;
            foreach (var renderer in t.GetComponentsInChildren<Renderer>(true)) renderer.enabled = visible;
        }

        static void MoveGhost()
        {
            if (_placing?.Ghost == null || Sandbox.Unit == null) return;
            var frame = _placing.Parent.Length > 0 ? Find(_placing.Parent) ?? HullFrame() : HullFrame();
            var ghost = _placing.Ghost.transform;
            ghost.gameObject.SetActive(_placing.Valid);
            ghost.position = frame.TransformPoint(new Vector3(_placing.Position[0], _placing.Position[1], _placing.Position[2]));
            ghost.rotation = frame.rotation * Quaternion.Euler(_placing.Rotation[0], _placing.Rotation[1], _placing.Rotation[2]);
            ghost.localScale = frame.lossyScale;
        }

        static float[] Local(Transform frame, Vector3 world)
        {
            var p = frame.InverseTransformPoint(world);
            return new[] { p.x, p.y, p.z };
        }

        /// <summary>Snaps to a mast for sensors, otherwise to the hull surface under the mouse.</summary>
        static void UpdateCandidate()
        {
            var camera = CameraManager.Main;
            var unit = Sandbox.Unit;
            var was = (_placing.Valid, _placing.Target);
            _placing.Valid = false;
            _placing.Target = "";
            if (camera != null && unit != null)
            {
                var parts = _doc.Parts();
                if (_placing.Part.Kind == "Sensor")
                    foreach (var mast in parts.Values.Where(p => p.Name.IndexOf("mast", StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        var t = Find(mast.Name);
                        if (t == null || !Renders.TryBounds(t.gameObject, out var bounds)) continue;
                        var top = new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
                        if (Vector2.Distance(camera.WorldToScreenPoint(top), Input.mousePosition) > 70f) continue;
                        _placing.Parent = mast.Name;
                        _placing.Position = Local(t, top);
                        _placing.Target = "Am " + mast.Label + " eingerastet";
                        _placing.Valid = true;
                        break;
                    }
                if (!_placing.Valid && Raycast(camera.ScreenPointToRay(Input.mousePosition), out var hit))
                {
                    _placing.Parent = "";
                    _placing.Position = Local(HullFrame(), hit);
                    _placing.Target = "Montagepunkt · Deck";
                    _placing.Valid = true;
                }
            }
            MoveGhost();
            if (was != (_placing.Valid, _placing.Target))
            {
                _hint = _placing.Valid ? "Klick bestätigt den Einbaupunkt." : "Kein Montagepunkt im freien Raum. Zeig auf das Deck oder einen Mast.";
                Refresh();
            }
        }

        static bool Raycast(Ray ray, out Vector3 point)
        {
            var best = float.MaxValue;
            point = default;
            foreach (var hit in Physics.RaycastAll(ray, 1000f, ~0, QueryTriggerInteraction.Collide))
            {
                if (hit.distance >= best || !hit.collider.transform.IsChildOf(Sandbox.Unit.transform)) continue;
                best = hit.distance;
                point = hit.point;
            }
            return best < float.MaxValue;
        }

        static void Confirm()
        {
            var placing = _placing;
            var part = placing.Part;
            _doc.Checkpoint();
            List<string> names;
            if (placing.Replaces != null)
            {
                names = _doc.ReplaceModel(placing.Replaces, part.Doc, part.Root);
                _doc.SetTransform(placing.Replaces, placing.Position, placing.Rotation);
                _change = "Modell ersetzt";
                _hint = "Modell ersetzt. Montageposition erhalten.";
            }
            else
            {
                names = _doc.AddPart(part.Doc, part.Root, placing.Parent, placing.Position, placing.Rotation);
                _change = "Teil hinzugefügt";
                _hint = "";
            }
            var parent = placing.Parent.Length > 0 ? ShipDoc.Pretty(placing.Parent) : "Rumpf";
            Installed.Add((part.Title, parent, part.ShipName + " · " + part.Source.Name));
            Pending.AddRange(names);
            if (!part.Source.IsBase && part.Source.Path != Mod.Path) PendingDependencies.Add(part.Source.Folder);
            var selected = placing.Replaces ?? names[0];
            var hint = _hint;
            EndPlacement();
            _hint = hint;
            _selected = selected;
            Respawn();
        }

        static readonly List<string> Pending = new List<string>();
        static readonly HashSet<string> PendingDependencies = new HashSet<string>();

        static void Respawn()
        {
            EditorStaging.Write(Unit.RelativeIni, _doc.Text);
            if (Sandbox.Spawn(Unit.Id, Unit.Domain, keepCamera: true) == null)
                _hint = "Das Spiel konnte diesen Stand nicht spawnen. Mach die Änderung rückgängig.";
            Refresh();
        }

        static void Undo()
        {
            if (!_doc.Undo()) return;
            _change = "Änderung rückgängig";
            _hint = "Änderung rückgängig.";
            Respawn();
        }

        static void Redo()
        {
            if (!_doc.Redo()) return;
            _change = "Änderung wiederhergestellt";
            _hint = "Änderung wiederhergestellt.";
            Respawn();
        }

        // ---------- transforms ----------

        static void ApplyTransform(string name, float[] position, float[] rotation)
        {
            foreach (var suffix in new[] { "", "_lod1", "_lod2", "_lod3" })
            {
                var t = Find(name + suffix);
                if (t == null) continue;
                t.localPosition = new Vector3(position[0], position[1], position[2]);
                t.localEulerAngles = new Vector3(rotation[0], rotation[1], rotation[2]);
            }
        }

        sealed class PartTarget : IGizmoTarget
        {
            public string Name;
            float[] _position, _rotation;
            bool _dragging;

            public string Label => Name;
            public bool IsValid => Find(Name) != null;
            public Vector3 Pivot => Find(Name).position;
            public Quaternion Frame => Find(Name).parent != null ? Find(Name).parent.rotation : Quaternion.identity;
            public IEnumerable<(Vector3 from, Vector3 to)> AlignLines => Enumerable.Empty<(Vector3, Vector3)>();

            public void Drag(Vector3 delta, bool rotate)
            {
                if (!_dragging)
                {
                    var part = _doc.Parts()[Name];
                    _position = (float[])part.Position.Clone();
                    _rotation = (float[])part.Rotation.Clone();
                    _doc.Checkpoint();
                    _dragging = true;
                }
                if (rotate)
                    for (var i = 0; i < 3; i++) _rotation[i] = Mathf.DeltaAngle(0f, _rotation[i] + delta[i]);
                else
                {
                    var parent = Find(Name).parent;
                    var world = Frame * delta;
                    var local = parent != null ? parent.InverseTransformVector(world) : world;
                    for (var i = 0; i < 3; i++) _position[i] += local[i];
                }
                ApplyTransform(Name, _position, _rotation);
            }

            public void EndDrag()
            {
                if (!_dragging) return;
                _dragging = false;
                _doc.SetTransform(Name, _position, _rotation);
                _change = _tool == Tool.Rotate ? "Drehung geändert" : "Position geändert";
                _hint = Label + " · " + _change;
                App.Run(Refresh);
            }

            public void Nudge(Vector3 delta, bool rotate)
            {
                Drag(delta, rotate);
                EndDrag();
            }
        }

        static void UpdateTarget()
        {
            if (_gizmo == null) return;
            _gizmo.RotateMode = _tool == Tool.Rotate;
            var wanted = _placing == null && _tool != Tool.Select ? _selected : null;
            if (wanted == null) _gizmo.Target = null;
            else if (!(_gizmo.Target is PartTarget t && t.Name == wanted)) _gizmo.Target = new PartTarget { Name = wanted };
        }

        // ---------- loop ----------

        static bool OverUi => Panels.Any(p => p.IsMouseOver) || _dialogs.Children.Count > 0;

        static void Tick()
        {
            if (Unit == null || Sandbox.Unit == null) return;
            if (!_catalogShown && _catalogTask.IsCompleted) Catalog();

            if (Input.GetMouseButtonDown(0) && _dragCard == null) _mouseDown = Input.mousePosition;
            var click = Input.GetMouseButtonUp(0) && !OverUi;

            if (_dragCard != null && Input.GetMouseButton(0) && !OverUi && Vector3.Distance(_mouseDown, Input.mousePosition) > 20f && _placing == null)
                Begin(_dragCard, null);

            if (_placing != null && _placing.Part != null && _placing.Replaces == null)
            {
                if (Input.GetMouseButtonDown(0) && !OverUi) _placing.Fixed = false;
                if (!_placing.Fixed && !OverUi) UpdateCandidate();
                // A drag that rotated the camera is not a confirmation.
                var dropped = _dragCard != null || Vector3.Distance(_mouseDown, Input.mousePosition) < 8f;
                if (click && dropped && _placing.Valid)
                {
                    _placing.Fixed = true;
                    Refresh();
                }
            }
            else if (_placing == null && click && !_gizmo.IsDragging && !_gizmo.IsHovering && Vector3.Distance(_mouseDown, Input.mousePosition) < 8f)
                Pick();

            if (Input.GetMouseButtonUp(0)) _dragCard = null;
        }

        static void Pick()
        {
            var camera = CameraManager.Main;
            if (camera == null) return;
            var ray = camera.ScreenPointToRay(Input.mousePosition);
            string best = null;
            var size = float.MaxValue;
            foreach (var part in _doc.Parts().Values)
            {
                var t = Find(part.Name);
                if (t == null) continue;
                foreach (var renderer in t.GetComponents<Renderer>())
                {
                    // Test in mesh space so a rotated part has a tight box; the smallest hit wins over the hull.
                    var mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
                    if (mesh == null || !renderer.enabled) continue;
                    var local = new Ray(t.InverseTransformPoint(ray.origin), t.InverseTransformDirection(ray.direction));
                    var extent = mesh.bounds.size.sqrMagnitude;
                    if (extent < size && mesh.bounds.IntersectRay(local))
                    {
                        size = extent;
                        best = part.Name;
                    }
                }
            }
            if (best != _selected) Select(best);
        }

        static void LateTick()
        {
            if (Singleton<MouseControlState>.InstanceExists())
                Singleton<MouseControlState>.Instance.ToolCapturesMouse = OverUi || _gizmo.IsHovering || _gizmo.IsDragging;
            _overlay.Begin();
            var selected = Find(_placing?.Replaces ?? _selected);
            if (selected != null && Renders.TryBounds(selected.gameObject, out var bounds))
                Box(bounds, StageOverlay.Highlight);
            if (_placing != null && _placing.Ghost != null && _placing.Valid)
                _overlay.Circle(_placing.Ghost.transform.position, Vector3.up, StageOverlay.ScreenSize(_placing.Ghost.transform.position, 36f), StageOverlay.Marker);
            _gizmo.Draw(_overlay);
            _overlay.End();
        }

        // StageOverlay.Box wants a transform; these bounds are already in world space.
        static void Box(Bounds b, UnityEngine.Color color)
        {
            Vector3 Corner(int i) => b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1));
            for (var i = 0; i < 8; i++)
                for (var bit = 1; bit < 8; bit <<= 1)
                    if ((i & bit) == 0) _overlay.Line(Corner(i), Corner(i | bit), color);
        }

        public static void Suspend()
        {
            EndPlacement();
            if (_gizmo != null) _gizmo.Target = null;
            if (_overlay != null) { _overlay.Begin(); _overlay.End(); }
        }

        static void Escape()
        {
            if (_dialogs.Children.Count > 0) CloseDialog();
            else if (_placing != null) { EndPlacement(); Refresh(); }
            else if (_selected != null) Select(null);
            else Leave();
        }

        // ---------- dialogs, save, leave ----------

        static void Dialog(FrameworkElement dialog) => _dialogs.Children.Add(dialog);
        static void CloseDialog() => _dialogs.Children.Clear();

        static void SaveDialog()
        {
            var changes = new StackPanel();
            foreach (var (part, parent, source) in Installed)
            {
                changes.Children.Add(Kit.Text(part + " → " + parent));
                changes.Children.Add(Kit.Note("Quelle · " + source).At(0, 0, 0, 8));
            }
            if (Installed.Count == 0) changes.Children.Add(Kit.Note(Dirty ? _change : "Keine neuen Teile."));
            var scroll = Kit.Scroll(changes);
            scroll.MaxHeight = 240;
            Dialog(Kit.Dialog(620, "Speichern & testen", Unit.Name + " · lokaler Mod",
                Kit.Stack(
                    Kit.Text("DATEIEN", 13, Kit.Muted), Kit.Text(Unit.RelativeIni),
                    Kit.Note("Der Creator legt den neuen Dateistand vor dem Spieltest ab.").At(0, 4),
                    Kit.Rule(), Kit.Text("EINBAU", 13, Kit.Muted).At(0, 0, 0, 8), scroll),
                Kit.Button("Zurück", CloseDialog),
                Kit.Button("Speichern & öffnen", () => App.Run(() => { Save(); Testbecken.Open(); }), "Primary")));
        }

        static void Save()
        {
            var text = _doc.Text;
            Core.Ini.Save(FilePath, text);
            _savedText = text;
            Unit.Revision++;
            var submodels = new HashSet<string>(_doc.SubmodelNames(), StringComparer.OrdinalIgnoreCase);
            Unit.AddedParts = Unit.AddedParts.Concat(Pending).Distinct().Where(submodels.Contains).ToList();
            Unit.Dependencies = Unit.Dependencies.Concat(PendingDependencies).Distinct().ToList();
            Mod.SaveRecord(Unit);
            Pending.Clear();
            PendingDependencies.Clear();
            Installed.Clear();
            App.Enable(Mod);
            CloseDialog();
        }

        /// <summary>Asks before unsaved changes are thrown away.</summary>
        static void Guard(Action leave)
        {
            if (!Dirty) { Discard(); leave(); return; }
            Dialog(Kit.Dialog(560, "Ungespeicherte Änderungen", Unit.Name,
                Kit.Text("Die Änderungen sind noch nicht in der Mod gespeichert.", wrap: true),
                Kit.Button("Abbrechen", CloseDialog),
                Kit.Button("Verwerfen", () => App.Run(() => { Discard(); leave(); })),
                Kit.Button("Speichern", () => App.Run(() => { Save(); leave(); }), "Primary")));
        }

        static void Discard()
        {
            CloseDialog();
            Pending.Clear();
            PendingDependencies.Clear();
            Installed.Clear();
        }

        static void Leave() => Guard(() =>
        {
            Suspend();
            var mod = Mod;
            Sandbox.Close(() => MenuScreens.Mod(mod, 0));
        });
    }
}
