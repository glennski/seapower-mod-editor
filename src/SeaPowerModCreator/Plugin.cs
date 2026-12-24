using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using ModCreator.Core;
using ModCreator.Ui;
using Noesis;
using SeaPower;
using SeapowerUI;
using SeapowerUI.ViewModels;
using UnityEngine;
using Path = System.IO.Path;

namespace ModCreator
{
    [BepInPlugin(Id, "Sea Power Mod Creator", "0.1.0")]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string Id = "modcreator.seapower";
        public static Plugin Instance { get; private set; }
        public static ManualLogSource Log { get; private set; }
        public static string Folder => Path.GetDirectoryName(Instance.Info.Location);

        MainMenuView _injected;

        void Awake()
        {
            Instance = this;
            Log = Logger;
            new Harmony(Id).PatchAll();
            SelfTest.Start(this);
            Log.LogInfo("Mod Creator ready");
        }

        void Update()
        {
            try
            {
                InjectMenuButton();
                Werft.Sandbox.Tick();
            }
            catch (Exception e)
            {
                Log.LogError(e);
            }
        }

        void LateUpdate()
        {
            try { Werft.Sandbox.LateTick(); }
            catch (Exception e) { Log.LogError(e); }
        }

        /// <summary>Adds "MOD CREATOR" below EXIT whenever the game builds a new main menu.</summary>
        void InjectMenuButton()
        {
            if (!Singleton<MenuSystemViewModel>.InstanceExists()) return;
            if (!(Singleton<MenuSystemViewModel>.Instance.CurrentWindow is MainMenuView menu) || menu == _injected) return;
            if (!(menu.FindName("scrollViewer") is ScrollViewer scroll) || !(scroll.Content is Panel panel)) return;
            var template = panel.Children.OfType<Button>().LastOrDefault();
            var button = new Button { Content = "MOD CREATOR", FontSize = 25 };
            if (template != null)
            {
                button.Style = template.Style;
                button.Margin = template.Margin;
                button.HorizontalAlignment = template.HorizontalAlignment;
            }
            button.Click += (o, e) => App.Run(MenuScreens.Start);
            panel.Children.Add(button);
            _injected = menu;
            Log.LogInfo("Main menu button added");
        }
    }

    static class App
    {
        public static string StreamingAssets => Application.streamingAssetsPath;
        public static string GameVersion => (Application.version ?? "").Split(' ')[0];

        /// <summary>Runs a UI action and keeps the game alive if it throws.</summary>
        public static void Run(Action action)
        {
            try { action(); }
            catch (Exception e)
            {
                Plugin.Log.LogError(e);
                Toast(e.Message);
            }
        }

        public static void Toast(string message)
        {
            if (Werft.Sandbox.Active) Werft.Sandbox.Status(message);
            else MenuScreens.Error(message);
        }

        public static void Show(FrameworkElement root) =>
            Singleton<MenuSystemViewModel>.Instance.CurrentWindow = new UserControl { Content = root };

        public static void ShowMainMenu() =>
            Singleton<MenuSystemViewModel>.Instance.CurrentWindow = new MainMenuView();

        /// <summary>Enabled content roots, weakest first, matching the game's load order.</summary>
        public static List<Source> Sources()
        {
            var result = new List<Source>();
            foreach (var d in Singleton<FileManager>.Instance.Directories.Reverse())
            {
                if (!d.IsChecked || !d.IsRootLayout || d.IsRuntimeMount) continue;
                var isBase = d.Kind == LayerKind.Base;
                result.Add(new Source
                {
                    Name = isBase ? "Basisspiel" : d.Name,
                    Path = d.DirectoryInfo.FullName,
                    IsBase = isBase,
                    IsWorkshop = d.IsSteam,
                });
            }
            return result;
        }

        /// <summary>Sources plus the edited mod itself, even while it is disabled.</summary>
        public static List<Source> Sources(ModProject mod)
        {
            var result = Sources().Where(s => !Same(s.Path, mod.Path)).ToList();
            result.Add(new Source { Name = mod.Name, Path = mod.Path });
            return result;
        }

        static bool Same(string a, string b) =>
            string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

        static SearchDirectory DirectoryOf(string folder) =>
            Singleton<FileManager>.Instance.Directories.FirstOrDefault(d =>
                string.Equals(d.DirectoryInfo.Name, folder, StringComparison.OrdinalIgnoreCase));

        public static bool IsEnabled(string folder) => DirectoryOf(folder)?.IsChecked == true;

        /// <summary>Call after writing mod files: the game caches both the file index and parsed inis.</summary>
        public static void Refresh()
        {
            IniHandler.invalidateCache();
            SpawnTemplateCache.Clear();
        }

        /// <summary>A mod the game does not load cannot be tested, so switch it on in the load order.</summary>
        public static void Enable(ModProject mod)
        {
            var files = Singleton<FileManager>.Instance;
            if (DirectoryOf(mod.Folder) == null) files.RefreshSearchDirectories();
            var directory = DirectoryOf(mod.Folder);
            if (directory == null)
            {
                Plugin.Log.LogWarning("The game does not list the mod folder " + mod.Folder);
                return;
            }
            if (!directory.IsChecked)
            {
                directory.IsChecked = true;
                files.SaveDirectories(files.Directories);
                files.RefreshSearchDirectories();
            }
            Refresh();
        }
    }

    /// <summary>
    /// The game turns the camera around the ship with the left button only (right needs Ctrl).
    /// In the Werft the right button does the same.
    /// </summary>
    [HarmonyPatch]
    static class OrbitPatch
    {
        [HarmonyPostfix, HarmonyPatch(typeof(InputHandler), nameof(InputHandler.OnUpdate))]
        static void RightDrag()
        {
            if (Werft.Sandbox.Ready && Input.GetMouseButton(1) && Singleton<CameraManager>.InstanceExists())
                Singleton<CameraManager>.Instance.LeftMousePressed = true;
        }
    }

    /// <summary>The Werft stands on open sea; waiting for terrain only costs seconds there.</summary>
    [HarmonyPatch]
    static class TerrainPatch
    {
        [HarmonyPrefix, HarmonyPatch(typeof(TerrainManager), nameof(TerrainManager.WaitForTerrainChunks))]
        static bool Skip(ref IEnumerator __result)
        {
            if (!Werft.Sandbox.Active) return true;
            __result = Enumerable.Empty<object>().GetEnumerator();
            return false;
        }
    }

    [HarmonyPatch]
    static class EscapePatch
    {
        [HarmonyPrefix, HarmonyPatch(typeof(CancelAction), nameof(CancelAction.cancel))]
        static bool Cancel()
        {
            if (!Werft.Sandbox.Active) return true;
            App.Run(Werft.Sandbox.Escape);
            return false;
        }
    }
}
