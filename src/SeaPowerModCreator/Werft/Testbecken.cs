using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ModCreator.Ui;
using Noesis;
using SeaPower.AircraftEditor;
using UnityEngine;
using Grid = Noesis.Grid;

namespace ModCreator.Werft
{
    /// <summary>Screens 31-34: spawns the saved files of the mod and checks what arrived in the game.</summary>
    static class Testbecken
    {
        enum State { Waiting, Loading, Ok, Failed }

        static readonly Dictionary<string, int> Loaded = new Dictionary<string, int>();
        static State _state;
        static string _message = "";

        /// <summary>The Werft respawned the unit with unsaved files, so no saved revision is in the game.</summary>
        public static void Forget(string unit) => Loaded.Remove(unit);

        public static void Open()
        {
            Editor.Suspend();
            _state = State.Waiting;
            _message = "Gespeichert · noch nicht im Testbecken geladen";
            Sandbox.OnTick = null;
            Sandbox.OnLateTick = null;
            Sandbox.OnEscape = () => Back();
            Sandbox.OnStatus = m => { _message = m; Build(); };
            Build();
        }

        static void Back() => Editor.Show();

        static void Build()
        {
            var unit = Editor.Unit;
            var mod = Editor.Mod;
            var stand = "Stand " + unit.Revision.ToString("00");
            var inGame = _state == State.Loading ? "Spawn läuft"
                : Loaded.TryGetValue(unit.Id, out var revision) ? "Stand " + revision.ToString("00") + " im Spiel"
                : "Noch nicht geladen";
            var status = _state == State.Loading ? "Einheit wird neu geladen" : _state == State.Ok ? "✓  Abgleich erfolgreich"
                : _state == State.Failed ? "Laden fehlgeschlagen" : "Wartet auf neuen Spawn";
            var button = _state == State.Loading ? "Einheit lädt..." : _state == State.Failed ? "Erneut spawnen" : "Einheit neu spawnen";

            var chip = Kit.Surface(Kit.Text(status), Kit.Input, 10, _state == State.Failed ? Kit.Accent : Kit.Outline);
            var panel = Kit.Stack(
                Kit.Title(unit.Name),
                Kit.Caption("DATEISTAND"), Kit.Text(stand + " gespeichert"), Kit.Note(unit.RelativeIni),
                Kit.Rule(),
                Kit.Caption("GELADENE TESTINSTANZ"), Kit.Text(inGame),
                chip.At(0, 16, 0, 8),
                Kit.Note(_message),
                Kit.Button(button, () => App.Run(() => Plugin.Instance.StartCoroutine(Spawn())), "Primary", _state != State.Loading).At(0, 16));
            var side = Kit.Surface(panel, Kit.PanelBg, 16);

            var top = Kit.Surface(Kit.Columns(
                (0, Kit.Across(12, Kit.Button("Zurück zur Werft", () => App.Run(Back)), Kit.Text(mod.Name + "  /  Testbecken", 18).At(0, 10))),
                (-1, null),
                (0, Kit.Text("Spawns aus dem lokalen Mod", 13, Kit.Muted).At(0, 14))), Kit.Bar, 8);

            var view = new Grid();
            view.Children.Add(Kit.Text("Testinstanz · " + unit.Name, 13).At(16, 14));
            var hint = Kit.Surface(Kit.Text(_message, 13), Kit.Bar, 8);
            hint.VerticalAlignment = VerticalAlignment.Bottom;
            hint.Margin = new Thickness(16);
            view.Children.Add(hint);

            var screen = Kit.Rows((60, top), (-1, Kit.Columns((340, side), (-1, view))));
            Sandbox.Show(screen);
            Sandbox.OnLateTick = () =>
            {
                if (SeaPower.Singleton<SeaPower.MouseControlState>.InstanceExists())
                    SeaPower.Singleton<SeaPower.MouseControlState>.Instance.ToolCapturesMouse = side.IsMouseOver || top.IsMouseOver;
            };
        }

        public static IEnumerator Spawn()
        {
            var unit = Editor.Unit;
            var mod = Editor.Mod;
            _state = State.Loading;
            _message = "Die Einheit wird aus dem lokalen Mod gelesen.";
            Build();
            yield return null;
            yield return null;
            App.Run(() =>
            {
                // Without the staging overlay the game reads exactly what was saved into the mod.
                EditorStaging.Unmount();
                App.Refresh();

                var missing = unit.Dependencies.FirstOrDefault(d => !App.IsEnabled(d));
                if (missing != null) { Fail("Abhängigkeit „" + missing + "“ ist deaktiviert. Aktiviere sie im Mod-Manager und starte den Test erneut."); return; }
                if (!App.IsEnabled(mod.Folder)) { Fail("Die Mod ist deaktiviert. Aktiviere sie im Mod-Manager und starte den Test erneut."); return; }

                var spawned = Sandbox.Spawn(unit.Id, unit.Domain, keepCamera: true);
                if (spawned == null) { Fail("Das Spiel konnte die Einheit nicht laden. Details stehen im Player.log."); return; }
                if (spawned._obp._objectIniName != unit.Id) { Fail("Geladen wurde " + spawned._obp._objectIniName + " statt " + unit.Id + "."); return; }
                var absent = unit.AddedParts.Where(p => !spawned._obp._objectsDictionary.ContainsKey(p)).ToList();
                if (absent.Count > 0) { Fail("Nicht geladen: " + string.Join(", ", absent)); return; }

                Loaded[unit.Id] = unit.Revision;
                _state = State.Ok;
                _message = unit.AddedParts.Count == 0 ? "Einheit " + unit.Id + " erkannt"
                    : unit.AddedParts.Count + " eingebaute Teile erkannt: " + string.Join(", ", unit.AddedParts.Take(4));
                Build();
            });
        }

        static void Fail(string reason)
        {
            _state = State.Failed;
            _message = reason;
            Plugin.Log.LogWarning(reason);
            Build();
        }
    }
}
