#if SELFTEST
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using ModCreator.Core;
using ModCreator.Ui;
using ModCreator.Werft;
using SeaPower;
using SeapowerUI;
using SeapowerUI.ViewModels;
using UnityEngine;
using Path = System.IO.Path;

namespace ModCreator
{
    /// <summary>Test builds only: walks the flows in the running game, takes screenshots and quits.</summary>
    static class SelfTest
    {
        const string ModName = "ModCreator Selftest";
        static string _shots;
        static int _failed, _shot;

        public static void Start(Plugin plugin)
        {
            // A marker file, not an environment variable: Steam may restart the game.
            var marker = Path.Combine(Plugin.Folder, "selftest.txt");
            if (!File.Exists(marker)) return;
            _shots = File.ReadAllText(marker).Trim();
            Directory.CreateDirectory(_shots);
            plugin.StartCoroutine(Run());
        }

        static void Do(string what, Action action)
        {
            try
            {
                action();
                Plugin.Log.LogInfo("SELFTEST ok   " + what);
            }
            catch (Exception e)
            {
                _failed++;
                Plugin.Log.LogError("SELFTEST FAIL " + what + ": " + (e.InnerException ?? e));
            }
        }

        static void Check(string what, bool ok) => Do(what, () => { if (!ok) throw new Exception("condition not met"); });

        static IEnumerator Shot(string name, float wait = 2f)
        {
            yield return new WaitForSecondsRealtime(wait);
            ScreenCapture.CaptureScreenshot(Path.Combine(_shots, (++_shot).ToString("00") + "-" + name + ".png"));
            yield return new WaitForSecondsRealtime(0.7f);
        }

        static IEnumerator Until(Func<bool> done, float timeout, string what)
        {
            var end = Time.realtimeSinceStartup + timeout;
            while (!done() && Time.realtimeSinceStartup < end) yield return null;
            Check(what, done());
        }

        static IEnumerator Fps(string what)
        {
            yield return new WaitForSecondsRealtime(1);
            var frames = Time.frameCount;
            var from = Time.realtimeSinceStartup;
            yield return new WaitForSecondsRealtime(3);
            Plugin.Log.LogInfo($"SELFTEST {what}: {(Time.frameCount - frames) / (Time.realtimeSinceStartup - from):F0} fps");
        }

        static object Call(Type type, string method, params object[] args) => AccessTools.Method(type, method).Invoke(null, args);
        static T Field<T>(Type type, string name) => (T)AccessTools.Field(type, name).GetValue(null);

        static IEnumerator Run()
        {
            yield return Until(() => Singleton<MenuSystemViewModel>.InstanceExists()
                && Singleton<MenuSystemViewModel>.Instance.CurrentWindow is MainMenuView, 240, "main menu reached");
            yield return new WaitForSecondsRealtime(8);
            // Only now: an instance that Steam restarts must leave the marker for its successor.
            File.Delete(Path.Combine(Plugin.Folder, "selftest.txt"));
            yield return Fps("main menu");
            Check("all patches are active", new[]
            {
                AccessTools.Method(typeof(CancelAction), nameof(CancelAction.cancel)),
                AccessTools.Method(typeof(InputHandler), nameof(InputHandler.OnUpdate)),
                AccessTools.Method(typeof(TerrainManager), nameof(TerrainManager.WaitForTerrainChunks)),
            }.All(m => Harmony.GetPatchInfo(m)?.Owners.Contains(Plugin.Id) == true));
            yield return Shot("menu");

            var folder = Path.Combine(App.StreamingAssets, Ini.Slug(ModName));
            if (Directory.Exists(folder)) Directory.Delete(folder, true);

            Do("start dialog", MenuScreens.Start);
            yield return Shot("start");

            ModProject mod = null;
            Do("create mod", () =>
            {
                mod = ModProject.Create(App.StreamingAssets, ModName, App.GameVersion);
                App.Enable(mod);
                MenuScreens.Mod(mod, 1, created: true);
            });
            Check("mod is enabled", mod != null && App.IsEnabled(mod.Folder));
            yield return Shot("mod-data");
            Do("empty unit tab", () => MenuScreens.Mod(mod, 0));
            yield return Shot("units-empty", 1);
            Do("template dialog", () => MenuScreens.Templates(mod, Domain.See));
            yield return Shot("templates", 4);

            var sources = App.Sources(mod);
            var kidd = UnitCatalog.List(sources, Domain.See).Single(u => u.Id == "usn_ddg_kidd");
            Do("create-unit dialog", () => MenuScreens.Create(mod, kidd, sources));
            yield return Shot("create-unit");

            UnitRecord unit = null;
            Do("create unit and open Werft", () =>
            {
                unit = mod.CreateUnit(kidd, sources, mod.SuggestUnitId(kidd), "Kidd Selftest");
                App.Enable(mod);
                Editor.Open(mod, unit);
            });
            yield return Until(() => Sandbox.Ready && Sandbox.Unit != null, 240, "unit spawned in the Werft");
            yield return Shot("werft", 8);

            var editor = typeof(Editor);
            Do("select forward turret", () => Call(editor, "Select", "MK45_Turret_1"));
            yield return Shot("werft-selected");

            yield return Fps("editor");
            Sandbox.Layer.Visibility = Noesis.Visibility.Collapsed;
            yield return Fps("editor with its UI hidden");
            Sandbox.Layer.Visibility = Noesis.Visibility.Visible;
            var tick = Sandbox.OnTick;
            var late = Sandbox.OnLateTick;
            Sandbox.OnTick = Sandbox.OnLateTick = null;
            yield return Fps("editor without its per-frame code");
            Sandbox.OnTick = tick;
            Sandbox.OnLateTick = late;
            Plugin.Log.LogInfo($"SELFTEST screen {Screen.width}x{Screen.height} vsync {QualitySettings.vSyncCount} target {Application.targetFrameRate}");
            Do("view does not block the mouse", () =>
            {
                // The same test the game uses to decide whether the mouse is over UI, at several spots of the view.
                var layer = Sandbox.Layer;
                var root = (Noesis.Visual)Noesis.VisualTreeHelper.GetRoot(layer);
                foreach (var (x, y) in new[] { (0.5f, 0.4f), (0.3f, 0.25f), (0.7f, 0.25f), (0.3f, 0.55f), (0.7f, 0.55f) })
                {
                    var point = root.PointFromScreen(layer.PointToScreen(new Noesis.Point(layer.ActualWidth * x, layer.ActualHeight * y)));
                    var hit = Noesis.VisualTreeHelper.HitTest(root, point).VisualHit;
                    if (hit != null) throw new Exception($"over the 3D view at {x}/{y} lies a {hit.GetType().Name}");
                }
            });

            var getParts = AccessTools.PropertyGetter(editor, "Parts");
            yield return Until(() => ((List<CatalogPart>)getParts.Invoke(null, null)).Count > 0, 120, "catalog read");

            List<CatalogPart> parts = null;
            Do("part catalog", () => parts = (List<CatalogPart>)AccessTools.PropertyGetter(editor, "Parts").Invoke(null, null));
            Check("catalog has parts", parts != null && parts.Count > 100);

            var ak = parts?.FirstOrDefault(p => p.Source.IsBase && p.Kind == "Waffe" && p.Title.IndexOf("AK", StringComparison.OrdinalIgnoreCase) >= 0);
            var before = Sandbox.Unit == null ? 0 : Sandbox.Unit._obp._objectsDictionary.Count;
            if (ak != null)
            {
                Do("start placement of " + ak.Title, () => Call(editor, "Begin", ak, null));
                Do("set drop point", () =>
                {
                    var placing = AccessTools.Field(editor, "_placing").GetValue(null);
                    var t = placing.GetType();
                    AccessTools.Field(t, "Position").SetValue(placing, new[] { 0f, 0.16f, 0.55f });
                    AccessTools.Field(t, "Fixed").SetValue(placing, true);
                    AccessTools.Field(t, "Valid").SetValue(placing, true);
                    AccessTools.Field(t, "Target").SetValue(placing, "Montagepunkt · Deck");
                    Call(editor, "MoveGhost");
                    Call(editor, "Refresh");
                    // A mouse resting over the window must not move the drop point.
                    Sandbox.OnTick = null;
                });
                yield return Shot("placement");
                Do("insert part", () => Call(editor, "Confirm"));
                Do("part sits where it was dropped", () =>
                {
                    var doc = Field<ShipDoc>(editor, "_doc");
                    var at = doc.Parts()[Field<string>(editor, "_selected")].Position;
                    if (Math.Abs(at[0]) > 0.001f || Math.Abs(at[1] - 0.16f) > 0.001f || Math.Abs(at[2] - 0.55f) > 0.001f)
                        throw new Exception("part is at " + string.Join(" ", at));
                });
                yield return new WaitForSecondsRealtime(3);
                Check("respawned with more submodels", Sandbox.Unit != null && Sandbox.Unit._obp._objectsDictionary.Count > before);
                yield return Shot("inserted");
                Do("select forward turret again", () => Call(editor, "Select", "MK45_Turret_1"));
                Do("start replace", () => Call(editor, "Begin", null, "MK45_Turret_1"));
                Do("preview replacement", () => Call(editor, "Preview", ak));
                yield return Shot("replace-preview");
                Do("replace model", () => Call(editor, "Confirm"));
                yield return Shot("replaced", 4);
                Do("undo", () => Call(editor, "Undo"));
                Do("redo", () => Call(editor, "Redo"));
                yield return new WaitForSecondsRealtime(3);
            }
            else Check("an AK mount exists in the base game", false);

            Do("save dialog", () => Call(editor, "SaveDialog"));
            yield return Shot("save-dialog");
            Do("save", () => Call(editor, "Save"));
            Do("open Testbecken", Testbecken.Open);
            yield return Shot("testbecken-waiting");
            Do("spawn test instance", () => Plugin.Instance.StartCoroutine(Testbecken.Spawn()));
            yield return new WaitForSecondsRealtime(6);
            Check("Testbecken check passed", Field<object>(typeof(Testbecken), "_state").ToString() == "Ok");
            yield return Shot("testbecken-done");

            Do("part preview in the Werft catalog", () =>
            {
                Editor.Show();
                var part = parts.FirstOrDefault(p => p.Source.IsWorkshop && p.Kind != "Aufbau");
                if (part == null) return;
                AccessTools.Field(editor, "_tab").SetValue(null, 2);
                AccessTools.Field(editor, "_search").SetValue(null, part.Title);
                Call(editor, "Choose", part);
            });
            yield return Shot("part-catalog", 4);

            Do("leave Werft", () => Sandbox.Close(() => MenuScreens.Mod(mod, 0)));
            yield return Until(() => Singleton<MenuSystemViewModel>.Instance.CurrentWindow.GetType() == typeof(Noesis.UserControl), 120, "back in the mod dialog");
            yield return Shot("units", 4);

            Do("Workshop unit in the template catalog", () =>
            {
                var workshop = UnitCatalog.List(sources.Where(s => s.IsWorkshop).ToList(), Domain.See).FirstOrDefault();
                MenuScreens.Templates(mod, Domain.See, workshop?.Id);
            });
            yield return Shot("template-catalog", 4);

            Do("systems catalog", () => MenuScreens.Mod(mod, 2));
            yield return Shot("systems");
            var screens = AccessTools.TypeByName("ModCreator.Ui.SystemScreens");
            Do("copy a system", () =>
            {
                var all = Field<List<SystemEntry>>(screens, "_all");
                Call(screens, "Copy", all.First(e => e.File == "modules" && e.Id == "FlightDeck"));
            });
            Do("select missing field", () =>
            {
                AccessTools.Field(screens, "_field").SetValue(null, "AlwaysRepairable");
                Call(screens, "Editor");
            });
            yield return Shot("system-edit");

            Do("clean up", () =>
            {
                Directory.Delete(folder, true);
                Singleton<FileManager>.Instance.RefreshSearchDirectories();
                Singleton<FileManager>.Instance.SaveDirectories(Singleton<FileManager>.Instance.Directories);
            });
            Plugin.Log.LogInfo("SELFTEST finished, " + _failed + " failed");
            yield return new WaitForSecondsRealtime(1);
            Application.Quit();
        }
    }
}
#else
namespace ModCreator
{
    static class SelfTest
    {
        public static void Start(Plugin plugin) { }
    }
}
#endif
