using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ModCreator.Core;
using ModCreator.Ui;
using Noesis;
using SeaPower;
using UnityEngine;
using Vector3 = UnityEngine.Vector3;
using Quaternion = UnityEngine.Quaternion;
using Transform = UnityEngine.Transform;
using TextureFormat = UnityEngine.TextureFormat;
using Rect = UnityEngine.Rect;
using Renderer = UnityEngine.Renderer;
using Color = UnityEngine.Color;
using Path = System.IO.Path;

namespace ModCreator.Werft
{
    /// <summary>Builds placement ghosts and model previews outside a spawned unit.</summary>
    static class Renders
    {
        const int Layer = 31;
        static readonly Dictionary<string, TextureSource> Cache = new Dictionary<string, TextureSource>();
        static string CacheFolder => Path.Combine(Application.persistentDataPath, "modcreator", "renders2");

        // ---------- meshes ----------

        static GameObject Instance(ShipDoc doc, string section, string meshKey, string materialKey)
        {
            string Or(string key, string fallback)
            {
                var value = doc.Get(section, key);
                return value.Length > 0 ? value : doc.Get("Models", fallback);
            }
            var mesh = doc.Get(section, meshKey);
            if (mesh.Length == 0) return new GameObject(section);
            var resources = Singleton<ResourceLoader>.Instance;
            var prefab = resources.getGameObjectResource(Or("ResourcesMeshFolder", "ResourcesFolder") + Or("RootMesh", "ResourcesRoot"));
            // Same order as the game's loader: a child of that name, else the whole prefab.
            var found = prefab == null ? null : prefab.transform.Find(mesh);
            if (found == null && prefab != null && prefab.name == mesh) found = prefab.transform;
            if (found == null) return new GameObject(section);
            var copy = UnityEngine.Object.Instantiate(found.gameObject);
            copy.SetActive(true);
            // A hull that is the prefab itself brings along everything else in the file (second hulls, variants).
            // Immediately, because the preview camera shoots in the same frame.
            if (found == prefab.transform)
                foreach (var child in copy.transform.Cast<Transform>().ToList()) UnityEngine.Object.DestroyImmediate(child.gameObject);
            var name = doc.Get(section, materialKey);
            if (name.Length == 0) name = doc.Get("Models", "ResourcesMaterial");
            var material = resources.getMaterialResource(Path.Join(Or("ResourcesMaterialFolder", "ResourcesFolder"), name));
            if (material != null)
                foreach (var renderer in copy.GetComponentsInChildren<Renderer>(true))
                    renderer.sharedMaterials = Enumerable.Repeat(material, renderer.sharedMaterials.Length).ToArray();
            foreach (var collider in copy.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.Destroy(collider);
            return copy;
        }

        static void Attach(GameObject child, GameObject parent, float[] position, float[] rotation)
        {
            child.transform.SetParent(parent.transform, false);
            child.transform.localPosition = new Vector3(position[0], position[1], position[2]);
            child.transform.localEulerAngles = new Vector3(rotation[0], rotation[1], rotation[2]);
        }

        /// <summary>A part (root and everything it brings along), or the whole unit when root is null.</summary>
        public static GameObject Build(ShipDoc doc, string root)
        {
            var go = new GameObject("ModCreatorPreview");
            var names = root == null ? doc.SubmodelNames() : doc.Closure(root);
            var built = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);
            // Like the game, drop whatever offset and rotation the model file gives the hull.
            if (root == null) Attach(Instance(doc, "Models", "ResourcesMesh", "ResourcesMaterial"), go, new float[3], new float[3]);
            foreach (var name in names)
                if (!doc.Get(name, "IsVisible").Equals("False", StringComparison.OrdinalIgnoreCase))
                    built[name] = Instance(doc, name, "Mesh", "Material");
            var origin = root == null ? new float[3] : Ini.Vec(doc.Get(root, "Position"));
            foreach (var pair in built)
            {
                var position = Ini.Vec(doc.Get(pair.Key, "Position"));
                var rotation = Ini.Vec(doc.Get(pair.Key, "Rotation"));
                var parent = doc.Get(pair.Key, "Parent");
                if (pair.Key == root) Attach(pair.Value, go, new float[3], new float[3]);
                else if (parent.Length > 0 && built.TryGetValue(parent, out var p)) Attach(pair.Value, p, position, rotation);
                else Attach(pair.Value, go, new[] { position[0] - origin[0], position[1] - origin[1], position[2] - origin[2] }, rotation);
            }
            return go;
        }

        public static bool TryBounds(GameObject go, out Bounds bounds)
        {
            var renderers = go.GetComponentsInChildren<Renderer>().Where(r => r.enabled && !(r is ParticleSystemRenderer)).ToList();
            bounds = renderers.Count > 0 ? renderers[0].bounds : default;
            foreach (var renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds);
            return renderers.Count > 0;
        }

        // ---------- images ----------

        static Texture2D Capture(GameObject model, int width, int height, bool cutout)
        {
            // Far below the sea so nothing of the scene is in the picture.
            model.transform.position = new Vector3(0f, -4000f, 0f);
            foreach (var t in model.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
            if (!TryBounds(model, out var bounds)) return null;

            var rig = new GameObject("ModCreatorCamera");
            var camera = rig.AddComponent<Camera>();
            camera.cullingMask = 1 << Layer;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = cutout ? new Color(0f, 0f, 0f, 0f) : new Color32(0x19, 0x25, 0x35, 0xFF);
            camera.renderingPath = RenderingPath.Forward;
            camera.orthographic = true;
            var direction = new Vector3(-0.75f, -0.45f, -0.5f).normalized;
            var radius = bounds.extents.magnitude;
            camera.transform.rotation = Quaternion.LookRotation(direction);
            camera.transform.position = bounds.center - direction * (radius * 4f);
            camera.nearClipPlane = 0.001f;
            camera.farClipPlane = radius * 10f;

            // Fit the projected box, not the sphere, so long hulls fill the picture.
            float x = 0f, y = 0f;
            for (var i = 0; i < 8; i++)
            {
                var corner = bounds.center + Vector3.Scale(bounds.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1));
                var local = camera.transform.InverseTransformPoint(corner);
                x = Mathf.Max(x, Mathf.Abs(local.x));
                y = Mathf.Max(y, Mathf.Abs(local.y));
            }
            camera.orthographicSize = Mathf.Max(y, x * height / width) * 1.05f;

            // Pictures are cached, so they must not depend on the scene they were taken in: no fog (it swallows
            // large ships, whose camera stands far off), fixed ambient light and only our own sun.
            var fog = RenderSettings.fog;
            var ambientMode = RenderSettings.ambientMode;
            var ambientLight = RenderSettings.ambientLight;
            var suns = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None)
                .Where(l => l.enabled && l.type == LightType.Directional).ToList();
            foreach (var sun in suns) sun.enabled = false;
            RenderSettings.fog = false;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.55f, 0.57f, 0.6f);

            var light = new GameObject("ModCreatorLight").AddComponent<Light>();
            light.type = LightType.Directional;
            light.cullingMask = 1 << Layer;
            light.intensity = 1f;
            light.transform.rotation = Quaternion.LookRotation(new Vector3(-0.3f, -0.8f, -0.2f));

            var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 4);
            var previous = RenderTexture.active;
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            var image = new Texture2D(width, height, TextureFormat.RGBA32, false);
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            image.Apply();
            RenderTexture.active = previous;
            camera.targetTexture = null;
            RenderTexture.ReleaseTemporary(target);
            UnityEngine.Object.DestroyImmediate(rig);
            UnityEngine.Object.DestroyImmediate(light.gameObject);
            RenderSettings.fog = fog;
            RenderSettings.ambientMode = ambientMode;
            RenderSettings.ambientLight = ambientLight;
            foreach (var sun in suns) sun.enabled = true;
            return image;
        }

        static Texture2D Shoot(ShipDoc doc, string root, int width, int height, bool cutout)
        {
            var model = Build(doc, root);
            try { return Capture(model, width, height, cutout); }
            finally { UnityEngine.Object.DestroyImmediate(model); }
        }

        static string Safe(string name) => string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));

        /// <summary>Rendered once, then served from the PNG cache. Null if the game has no mesh for it.</summary>
        static TextureSource Image(string key, Func<ShipDoc> doc, string root)
        {
            if (Cache.TryGetValue(key, out var cached)) return cached;
            try
            {
                var path = Path.Combine(CacheFolder, Safe(key) + ".png");
                Texture2D texture;
                if (File.Exists(path))
                {
                    texture = new Texture2D(2, 2);
                    texture.LoadImage(File.ReadAllBytes(path));
                }
                else
                {
                    texture = Shoot(doc(), root, 640, 360, cutout: false);
                    if (texture == null) return null;
                    Directory.CreateDirectory(CacheFolder);
                    File.WriteAllBytes(path, texture.EncodeToPNG());
                }
                return Cache[key] = new TextureSource(texture);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("No preview for " + key + ": " + e.Message);
                return null;
            }
        }

        static void Forget(string key)
        {
            Cache.Remove(key);
            var path = Path.Combine(CacheFolder, Safe(key) + ".png");
            if (File.Exists(path)) File.Delete(path);
        }

        static string Key(Unit unit) => "unit_" + unit.Source.Folder + "_" + unit.Id;
        static string Key(CatalogPart part) => "part_" + part.Source.Folder + "_" + part.Ship + "_" + part.Root;

        static readonly Queue<(Image image, string key, Func<ShipDoc> doc, string root)> Waiting =
            new Queue<(Image, string, Func<ShipDoc>, string)>();
        static bool _working;

        /// <summary>Shows the cached picture at once, otherwise renders it a moment later.</summary>
        public static void Preview(Image image, Unit unit) =>
            Request(image, Key(unit), () => new ShipDoc(File.ReadAllText(unit.IniPath)), null);

        public static void Preview(Image image, CatalogPart part) => Request(image, Key(part), () => part.Doc, part.Root);

        /// <summary>Drops the pictures nobody is looking at any more.</summary>
        public static void CancelPreviews() => Waiting.Clear();

        static void Request(Image image, string key, Func<ShipDoc> doc, string root)
        {
            if (Cache.TryGetValue(key, out var cached))
            {
                image.Source = cached;
                return;
            }
            Waiting.Enqueue((image, key, doc, root));
            if (!_working) Plugin.Instance.StartCoroutine(Work());
        }

        static IEnumerator Work()
        {
            _working = true;
            while (Waiting.Count > 0)
            {
                // One picture at a time, and none while the mouse drags the camera or a part.
                yield return new WaitForSecondsRealtime(0.1f);
                if (Waiting.Count == 0 || Input.GetMouseButton(0) || Input.GetMouseButton(1)) continue;
                var (image, key, doc, root) = Waiting.Dequeue();
                image.Source = Image(key, doc, root);
            }
            _working = false;
        }

        // ---------- material details for the selected catalog entry ----------

        sealed class Item
        {
            public string Title, Subtitle, Key, Root;
            public Func<ShipDoc> Doc;
        }

        public static void Inspect(ModProject mod, CatalogPart part, Action<FrameworkElement> show, Action close, Action refresh) =>
            Detail(mod, new Item
            {
                Title = part.Title, Subtitle = part.Source.Name + " · " + part.Kind,
                Key = Key(part), Root = part.Root, Doc = () => part.Doc,
            }, show, close, refresh);

        public static void Inspect(ModProject mod, Unit unit, Action<FrameworkElement> show, Action close, Action refresh) =>
            Detail(mod, new Item
            {
                Title = unit.ClassName, Subtitle = unit.Source.Name + " · " + unit.Id,
                Key = Key(unit), Doc = () => new ShipDoc(File.ReadAllText(unit.IniPath)),
            }, show, close, refresh);

        static List<(string mesh, string texture)> Materials(Item item)
        {
            var model = Build(item.Doc(), item.Root);
            try
            {
                return model.GetComponentsInChildren<Renderer>(true)
                    .SelectMany(r => r.sharedMaterials.Select(m => (r.name, m != null && m.mainTexture != null ? m.mainTexture.name : null)))
                    .Distinct().ToList();
            }
            finally { UnityEngine.Object.DestroyImmediate(model); }
        }

        static void Detail(ModProject mod, Item item, Action<FrameworkElement> show, Action close, Action refresh)
        {
            var textures = Materials(item);
            var main = textures.Select(t => t.texture).FirstOrDefault(t => t != null);
            var image = new Image { Width = 640, Height = 360, Source = Image(item.Key, item.Doc, item.Root) };
            show(Kit.Dialog(700, item.Title, item.Subtitle,
                Kit.Stack(image,
                    Kit.Text(main != null ? "Farbtextur · " + main : "Farbtextur fehlt").At(0, 12)),
                Kit.Button("Schließen", close),
                Kit.Button("Material prüfen", () => App.Run(() => Check(mod, item, show, close, refresh))),
                Kit.Button("PNG für Doku exportieren", () => App.Run(() => Export(mod, item, show, close)), "Primary")));
        }

        /// <summary>Screens 42 and 43.</summary>
        static void Check(ModProject mod, Item item, Action<FrameworkElement> show, Action close, Action refresh)
        {
            var textures = Materials(item);
            var missing = textures.Count(t => t.texture == null);
            var list = new StackPanel();
            foreach (var (mesh, texture) in textures)
                list.Children.Add(Kit.Split(mesh, texture ?? "Farbtextur fehlt").At(0, 0, 0, 6));
            var scroll = Kit.Scroll(list);
            scroll.MaxHeight = 320;
            var summary = (textures.Count - missing) + " von " + textures.Count + " Farbtexturen in der Vorschau";
            var body = Kit.Stack(scroll, Kit.Note(summary).At(0, 12));
            if (missing > 0) body.Children.Add(Kit.Note("Ohne Farbtextur zeigt die Vorschau das neutrale Material."));
            show(Kit.Dialog(620, missing > 0 ? "Farbtextur fehlt" : "Material prüfen", item.Title, body,
                Kit.Button("Zurück", () => App.Run(() => Detail(mod, item, show, close, refresh))),
                Kit.Button("Vorschau neu anfordern", () => App.Run(() =>
                {
                    Forget(item.Key);
                    refresh();
                    Detail(mod, item, show, close, refresh);
                }), "Primary")));
        }

        /// <summary>Screens 44 and 45.</summary>
        static void Export(ModProject mod, Item item, Action<FrameworkElement> show, Action close)
        {
            var name = Safe(item.Title.ToLowerInvariant().Replace(' ', '-')) + ".png";
            var box = Kit.Box(name, v => name = v, 320);
            box.HorizontalAlignment = HorizontalAlignment.Left;
            show(Kit.Dialog(520, "PNG für Doku exportieren", item.Title,
                Kit.Stack(Kit.Caption("Dateiname"), box.At(0, 4, 0, 8), Kit.Note("PNG · freigestellt · aktuelle Modellansicht")),
                Kit.Button("Abbrechen", close),
                Kit.Button("PNG exportieren", () => App.Run(() =>
                {
                    var file = Safe(name.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? name : name + ".png");
                    var path = Path.Combine(mod.Path, "documentation", file);
                    var texture = Shoot(item.Doc(), item.Root, 1920, 1080, cutout: true)
                        ?? throw new InvalidOperationException("Für dieses Modell gibt es keine Vorschau.");
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.WriteAllBytes(path, texture.EncodeToPNG());
                    UnityEngine.Object.Destroy(texture);
                    show(Kit.Dialog(620, "PNG exportiert", item.Title,
                        Kit.Text("StreamingAssets/" + mod.Folder + "/documentation/" + file, wrap: true),
                        Kit.Button("Schließen", close, "Primary")));
                }), "Primary")));
        }

    }
}
