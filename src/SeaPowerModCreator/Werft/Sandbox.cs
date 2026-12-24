using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ModCreator.Core;
using ModCreator.Ui;
using Noesis;
using SeaPower;
using SeaPower.AircraftEditor;
using SeapowerUI;
using SeapowerUI.ViewModels;
using UnityEngine;
using Path = System.IO.Path;
using UnityEngine.SceneManagement;
using Grid = Noesis.Grid;
using Vector3 = UnityEngine.Vector3;

namespace ModCreator.Werft
{
    /// <summary>
    /// An empty tool mission with the edited unit held still in it. Unsaved work lives in the game's
    /// staging overlay, so the unit is always built by the game's own loader.
    /// </summary>
    static class Sandbox
    {
        // The official aircraft editor's mission. Its placeholder aircraft gives camera and terrain
        // something to load around; it is removed once our unit stands.
        const string Mission = "missions/Demo/AircraftEditorMission.ini";

        public static bool Active { get; private set; }
        public static bool Ready { get; private set; }
        public static ObjectBase Unit { get; private set; }

        /// <summary>Set by whoever owns the screen; called every frame and on Escape.</summary>
        public static Action OnTick, OnLateTick, OnEscape;
        public static Action<string> OnStatus;

        static Grid _layer;
        static GeoPosition _stand;
        static readonly List<(UIElement element, Visibility visibility)> Hidden = new List<(UIElement, Visibility)>();

        public static void Open(Action ready)
        {
            if (Active)
            {
                if (Ready) ready();
                return;
            }
            var path = Singleton<FileManager>.Instance.GetFile(Mission)
                       ?? throw new FileNotFoundException("Die Mission " + Mission + " fehlt im Spiel.");
            Renders.CancelPreviews();
            Plugin.Log.LogInfo("Werft: loading " + path);
            _openedAt = Time.realtimeSinceStartup;
            _reported = false;
            Active = true;
            Ready = false;
            EditorStaging.Mount();
            Globals._toolMission = Globals.ToolMissionKind.AircraftEditor;
            Globals.OpenMission(path);
            MissionManager.DoLoad(new List<LoadAction>
            {
                new LoadAction(1, "SettingGameToPlay", UnPause()),
                new LoadAction(0, "ModCreator", WaitForScene(ready)),
            });
        }

        static IEnumerator UnPause()
        {
            GameTime.StopTimeCompression();
            Singleton<InputHandler>.Instance.IsInPauseMode.Value = false;
            yield return null;
        }

        static IEnumerator WaitForScene(Action ready)
        {
            while (!Singleton<SceneCreator>.InstanceExists() || !Singleton<SceneCreator>.Instance.IsLoadingDone
                   || !Singleton<RenderPosition>.InstanceExists() || MainGameView.Instance == null)
                yield return null;
            yield return null;
            Ready = true;
            Plugin.Log.LogInfo($"Werft: scene ready after {Time.realtimeSinceStartup - _openedAt:F1} s");
            var failed = false;
            try
            {
                ready();
                Plugin.Log.LogInfo($"Werft: editor open after {Time.realtimeSinceStartup - _openedAt:F1} s");
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Werft: could not open the editor: " + e);
                failed = true;
            }
            // Never leave the player in an empty mission.
            if (failed) Plugin.Instance.StartCoroutine(Abort("Die Werft konnte nicht geöffnet werden. Details stehen in BepInEx/LogOutput.log."));
        }

        static IEnumerator Abort(string reason)
        {
            yield return new WaitForSecondsRealtime(1f);
            Close(() =>
            {
                MenuScreens.Start();
                MenuScreens.Error(reason);
            });
        }

        static float _openedAt;
        static string _step;
        static bool _reported;

        /// <summary>Replaces the game HUD with the given screen.</summary>
        public static void Show(FrameworkElement screen)
        {
            var host = (Grid)MainGameView.Instance.Content;
            if (_layer == null || !host.Children.Contains(_layer))
            {
                Hidden.Clear();
                foreach (var child in host.Children)
                {
                    Hidden.Add((child, child.Visibility));
                    child.Visibility = Visibility.Collapsed;
                }
                _layer = new Grid();
                Grid.SetColumnSpan(_layer, Math.Max(1, host.ColumnDefinitions.Count));
                Grid.SetRowSpan(_layer, Math.Max(1, host.RowDefinitions.Count));
                Panel.SetZIndex(_layer, 10000);
                host.Children.Add(_layer);
            }
            _layer.Children.Clear();
            _layer.Children.Add(screen);
        }

        public static Grid Layer => _layer;

        public static void Status(string message) => OnStatus?.Invoke(message);

        // ---------- the unit ----------

        public static void Despawn()
        {
            if (Unit != null && !Unit.IsDestroyed)
            {
                Singleton<ObjectsManager>.Instance.FreeSerialNumber(Unit._obp._objectIniName, Unit._obp._objectVariantReference, Unit._obp._objectSerialNumber);
                Unit.destroyObject(keepInFlightEffectAlive: false, score: false);
            }
            Unit = null;
        }

        /// <summary>Spawns the unit from the files the game currently sees. Null if the game rejects it.</summary>
        public static ObjectBase Spawn(string id, Domain domain, bool keepCamera)
        {
            var camera = Singleton<CameraManager>.Instance;
            var started = Time.realtimeSinceStartup;
            var distance = keepCamera && Unit != null ? camera.getDistanceToPivot() : -1f;
            Despawn();
            App.Refresh();

            var objects = Singleton<ObjectsManager>.Instance;
            var centre = Singleton<SceneCreator>.Instance.GeoCenterPosition;
            _stand = centre;
            _stand._height = domain == Domain.Luft ? 7.0 : 0.0;
            var number = objects._listOfAllObjects.Count + 1;
            var side = Globals._playerTaskforce;
            var heading = new Vector3(0f, 0f, 0f);
            var definition = Utils.openIniFile("/" + Domains.Folder(domain), "/" + id + ".ini");
            var unitType = definition?.readValue("General", "UnitType", "") ?? "";

            if (domain == Domain.Land)
                Unit = objects.createLandUnit("Default", "Default", id, number, centre, _stand, 0, heading, side);
            else if (domain == Domain.Luft)
            {
                var squadrons = Utils.openIniFile("/aircraft", "/" + id + "_squadrons.ini", logErrors: false);
                var squadron = squadrons?.getNamesOfAllSections().FirstOrDefault(s => s != "General" && s != "Default") ?? "Default";
                Unit = unitType.Equals("Helicopter", StringComparison.OrdinalIgnoreCase)
                    ? (ObjectBase)objects.createHelicopter(squadron, "Default", null, null, id, number, centre, _stand, heading, side)
                    : objects.createAircraft(squadron, "Default", null, null, id, number, centre, _stand, heading, side, createMinimapSymbol: true, loadWeaponSystems: true);
            }
            else if (unitType.Equals("Submarine", StringComparison.OrdinalIgnoreCase))
                Unit = objects.createSubmarine("Variant1", "Default", id, number, centre, _stand, 0, heading, side, "", loadAsync: false);
            else
                Unit = objects.createShip("Variant1", "Default", id, number, centre, _stand, 0, heading, side, "", loadAsync: false);

            Plugin.Log.LogInfo($"Werft: spawn {id} {(Unit == null ? "failed" : "ok")} in {Time.realtimeSinceStartup - started:F1} s");
            if (Unit == null) return null;
            foreach (var other in objects._listOfAllObjects.Where(o => o is Aircraft && o != Unit && !o.IsDestroyed).ToList())
            {
                objects.FreeSerialNumber(other._obp._objectIniName, other._obp._objectVariantReference, other._obp._objectSerialNumber);
                other.destroyObject(keepInFlightEffectAlive: false, score: false);
            }
            if (Unit is Aircraft aircraft)
            {
                aircraft._isInFlight = false;
                aircraft._unlimitedFuel = true;
                aircraft._correctAltitudeOnSpawn = false;
                aircraft.SetEditorStandPhysicsModel();
            }
            Hold();
            objects.setActiveObject(Unit);
            Singleton<RenderPosition>.Instance.switchToObject(Unit, performSmoothMove: false, keepCamera);
            camera.MinZoomDistanceOverride = 0.005f;
            if (distance > 0f) camera.setDistanceToPivot(distance);
            return Unit;
        }

        static void Hold()
        {
            if (Unit == null || Unit.IsDestroyed) return;
            Unit._geoPosition = _stand;
            Unit.transform.position = Utils.longLatToLocalV3(_stand, Globals._currentCenterTile);
            Unit.transform.rotation = UnityEngine.Quaternion.identity;
        }

        // ---------- loop ----------

        public static void Tick()
        {
            if (!Active) return;
            // Leaving through any other path (a game menu, a crash of the mission) ends the session.
            if (Ready && MainGameView.Instance == null)
            {
                Reset();
                return;
            }
            // Where the load time goes: one line per step of the game's load screen.
            if (!Ready && Singleton<LoadScreen>.InstanceExists() && Singleton<LoadScreen>.Instance.LoadText != _step)
            {
                _step = Singleton<LoadScreen>.Instance.LoadText;
                Plugin.Log.LogInfo($"Werft: {Time.realtimeSinceStartup - _openedAt:F1} s {_step}");
            }
            if (!Ready && !_reported && Time.realtimeSinceStartup - _openedAt > 90f)
            {
                _reported = true;
                Plugin.Log.LogWarning("Werft: still loading after 90 s. scene="
                    + (Singleton<SceneCreator>.InstanceExists() && Singleton<SceneCreator>.Instance.IsLoadingDone)
                    + " camera=" + Singleton<RenderPosition>.InstanceExists() + " view=" + (MainGameView.Instance != null));
            }
            if (Ready) OnTick?.Invoke();
        }

        public static void LateTick()
        {
            if (!Active || !Ready) return;
            Hold();
            OnLateTick?.Invoke();
        }

        public static void Escape() => OnEscape?.Invoke();

        static void Reset()
        {
            Active = false;
            Ready = false;
            Unit = null;
            _layer = null;
            OnTick = OnLateTick = OnEscape = null;
            OnStatus = null;
            EditorStaging.Unmount();
            Globals._toolMission = Globals.ToolMissionKind.None;
            if (Singleton<MouseControlState>.InstanceExists()) Singleton<MouseControlState>.Instance.ToolCapturesMouse = false;
            if (Singleton<CameraManager>.InstanceExists()) Singleton<CameraManager>.Instance.MinZoomDistanceOverride = -1f;
            App.Refresh();
        }

        /// <summary>Unloads the mission and returns to a menu screen.</summary>
        public static void Close(Action showMenu)
        {
            Renders.CancelPreviews();
            Despawn();
            Reset();
            var scenes = Singleton<BackgroundSceneController>.Instance;
            scenes.loadActions = new List<LoadAction>();
            SceneManager.SetActiveScene(SceneManager.GetSceneByBuildIndex(1));
            App.ShowMainMenu();
            scenes.loadActions.Add(new LoadAction(1, "Unload", MissionManager.DoUnload()));
            scenes.loadActions.Add(new LoadAction(0, "ModCreatorMenu", AfterUnload(showMenu)));
            scenes.StartCoroutine(Singleton<LoadScreen>.Instance.ExecuteLoadScreen(scenes.loadActions));
        }

        static IEnumerator AfterUnload(Action showMenu)
        {
            yield return null;
            App.Run(showMenu);
        }
    }
}
