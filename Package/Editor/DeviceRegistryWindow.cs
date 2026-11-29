using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace LTA.UniversalQA
{
    [Serializable]
    internal sealed class DeviceRegistry
    {
        public int schemaVersion;
        public Profile[] profiles;
        public Destination[] matrix;

        [Serializable] internal sealed class Profile
        {
            public string id, manufacturer, model, modelCode, os, osVersion, formFactor, sourceKind;
            public ScreenSpec[] screens;
            public Capability[] capabilities;
            public Origin source;
        }

        [Serializable] internal sealed class Destination { public string family, target, status; }
        [Serializable] internal sealed class Capability { public string name, state; }
        [Serializable] internal sealed class Origin { public string file, url, sha256, method; }
        [Serializable] internal sealed class ScreenSpec { public int width, height; public OrientationSpec[] orientations; }
        [Serializable] internal sealed class OrientationSpec { public int orientation; public BoundsSpec safeArea; public BoundsSpec[] cutouts; }
        [Serializable] internal sealed class BoundsSpec { public float x, y, width, height; }

        internal static DeviceRegistry Read(string file)
        {
            var data = JsonUtility.FromJson<DeviceRegistry>(File.ReadAllText(file));
            if (data == null || data.schemaVersion != 1 || data.profiles == null || data.matrix == null ||
                data.profiles.Any(item => item == null || string.IsNullOrWhiteSpace(item.model) || string.IsNullOrWhiteSpace(item.id)) ||
                data.matrix.Any(item => item == null || item.status is not ("NOT_VERIFIED" or "NOT_APPLICABLE" or "BLOCKED")))
                throw new InvalidDataException("Choose a device registry JSON with schema version 1.");
            return data;
        }

        internal static DeviceViewport Viewport(Profile profile, ScreenSpec screen, OrientationSpec orientation)
        {
            var landscape = orientation?.orientation is 3 or 4;
            var width = landscape ? screen.height : screen.width;
            var height = landscape ? screen.width : screen.height;
            if (width <= 0 || height <= 0) throw new InvalidDataException("The profile has no valid viewport size.");
            var viewport = new DeviceViewport { name = profile.model, width = width, height = height, coverage = "Editor simulation" };
            if (orientation?.safeArea != null)
            {
                var safe = Region(orientation.safeArea, width, height, false);
                viewport.left = safe.x;
                viewport.bottom = safe.y;
                viewport.right = width - safe.x - safe.width;
                viewport.top = height - safe.y - safe.height;
            }
            viewport.cutouts = (orientation?.cutouts ?? Array.Empty<BoundsSpec>())
                .Select(item => Region(item, width, height, true)).ToArray();
            return viewport;
        }

        static ViewportHinge Region(BoundsSpec rect, int width, int height, bool cutout)
        {
            if (rect == null || !(rect.x >= 0 && rect.y >= 0 && rect.width > 0 && rect.height > 0 &&
                rect.x + rect.width <= width && rect.y + rect.height <= height))
                throw new InvalidDataException("A screen region must fit inside the oriented viewport.");
            var x = cutout ? Mathf.FloorToInt(rect.x) : Mathf.CeilToInt(rect.x);
            var y = cutout ? Mathf.FloorToInt(rect.y) : Mathf.CeilToInt(rect.y);
            var right = cutout ? Mathf.CeilToInt(rect.x + rect.width) : Mathf.FloorToInt(rect.x + rect.width);
            var top = cutout ? Mathf.CeilToInt(rect.y + rect.height) : Mathf.FloorToInt(rect.y + rect.height);
            var region = new ViewportHinge { name = "Cutout", x = x, y = y,
                width = right - x, height = top - y };
            if (region.width <= 0 || region.height <= 0) throw new InvalidDataException("Screen regions must cover at least one full pixel.");
            return region;
        }
    }

    internal sealed class DeviceRegistryWindow : EditorWindow
    {
        DeviceRegistry registry;
        string file, error, query = "";
        int profileIndex, screenIndex, orientationIndex;
        bool showMatrix;
        Vector2 scroll;

        internal static void Open() => GetWindow<DeviceRegistryWindow>("Device Registry");

        void OnGUI()
        {
            if (GUILayout.Button("Open device registry JSON"))
            {
                var chosen = EditorUtility.OpenFilePanel("Select device registry", "", "json");
                if (!string.IsNullOrEmpty(chosen)) LoadRegistry(chosen);
            }
            if (!string.IsNullOrEmpty(error)) EditorGUILayout.HelpBox(error, MessageType.Warning);
            if (registry == null) return;
            using var view = new EditorGUILayout.ScrollViewScope(scroll);
            scroll = view.scrollPosition;
            EditorGUILayout.LabelField(file, EditorStyles.wordWrappedMiniLabel);
            query = EditorGUILayout.TextField("Find model", query);
            var found = registry.profiles.Where(item => item.model.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
            if (found.Length > 0)
            {
                var visible = found.Take(100).ToArray();
                profileIndex = EditorGUILayout.Popup("Profile", Mathf.Clamp(profileIndex, 0, visible.Length - 1),
                    Array.ConvertAll(visible, item => $"{item.model} · {item.sourceKind}"));
                if (found.Length > visible.Length) EditorGUILayout.LabelField($"{visible.Length} of {found.Length} models shown");
                DrawProfile(visible[profileIndex]);
            }
            else EditorGUILayout.LabelField("No models match this search.");
            showMatrix = EditorGUILayout.Foldout(showMatrix, "Compatibility coverage", true);
            if (showMatrix)
                foreach (var item in registry.matrix)
                    EditorGUILayout.LabelField($"{item.family} · {item.target} · {item.status}", EditorStyles.wordWrappedLabel);
        }

        void LoadRegistry(string path)
        {
            registry = null;
            file = path;
            try { registry = DeviceRegistry.Read(path); error = null; }
            catch (Exception exception) when (exception is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException)
            { error = exception.Message; }
        }

        void DrawProfile(DeviceRegistry.Profile profile)
        {
            EditorGUILayout.LabelField($"{profile.manufacturer} · {profile.os} {profile.osVersion} · {profile.formFactor}", EditorStyles.wordWrappedLabel);
            EditorGUILayout.LabelField("Device metadata. Compatibility requires execution evidence.", EditorStyles.wordWrappedLabel);
            foreach (var capability in profile.capabilities ?? Array.Empty<DeviceRegistry.Capability>())
                EditorGUILayout.LabelField(capability.name, capability.state);
            var screens = profile.screens ?? Array.Empty<DeviceRegistry.ScreenSpec>();
            if (screens.Length == 0) return;
            screenIndex = EditorGUILayout.Popup("Screen", Mathf.Clamp(screenIndex, 0, screens.Length - 1),
                Array.ConvertAll(screens, item => $"{item.width} × {item.height}"));
            var screen = screens[screenIndex];
            var orientations = screen.orientations ?? Array.Empty<DeviceRegistry.OrientationSpec>();
            DeviceRegistry.OrientationSpec orientation = null;
            if (orientations.Length > 0)
            {
                orientationIndex = EditorGUILayout.Popup("Orientation", Mathf.Clamp(orientationIndex, 0, orientations.Length - 1),
                    Array.ConvertAll(orientations, item => ((ScreenOrientation)item.orientation).ToString()));
                orientation = orientations[orientationIndex];
            }
            var canvas = Selection.activeGameObject ? Selection.activeGameObject.GetComponentInParent<Canvas>() : null;
            using (new EditorGUI.DisabledScope(!canvas))
                if (GUILayout.Button("Simulate on selected canvas"))
                    GetWindow<Dashboard>("LTA Universal QA").Execute("Validate registry viewport",
                        () => Diagnostics.Viewport((RectTransform)canvas.transform, DeviceRegistry.Viewport(profile, screen, orientation)));
        }
    }
}
