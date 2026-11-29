using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace LTA.UniversalQA
{
    [Serializable]
    public sealed class Finding
    {
        public string code;
        public string location;
        public string detail;
        public FindingTarget target;
        public Finding(string code, string location, string detail)
            : this(code, location, detail, null) { }

        internal Finding(string code, string location, string detail, FindingTarget target)
        { this.code = code; this.location = location; this.detail = detail; this.target = target; }
    }

    [Serializable]
    public sealed class ScanReport
    {
        public string kind;
        public string buildId, artifactSha256;
        public string runId, operation, executionStatus, startedAt, finishedAt, executionError;
        public int assets;
        public List<Finding> findings = new();
    }

    public static class Diagnostics
    {
        public static ScanReport Project()
        {
            var result = new ScanReport { kind = "project" };
            foreach (var path in ProjectAssets())
            {
                var scan = Asset(path);
                result.assets += scan.assets;
                result.findings.AddRange(scan.findings);
            }
            return result;
        }

        internal static string[] ProjectAssets()
        {
            var folders = new[] { "Assets" };
            return AssetDatabase.FindAssets("t:Prefab", folders).Concat(AssetDatabase.FindAssets("t:Scene", folders))
                .Distinct().Select(AssetDatabase.GUIDToAssetPath).Where(path => !string.IsNullOrEmpty(path))
                .OrderBy(path => path, StringComparer.Ordinal).ToArray();
        }

        internal static ScanReport Asset(string path)
        {
            var report = new ScanReport { kind = "asset", assets = 1 };
            try { VisitAsset(path, root => Inspect(root, path, report.findings)); }
            catch (System.IO.FileNotFoundException error)
            { report.findings.Add(new Finding("UNREADABLE_ASSET", path, error.Message, FindingTarget.ForAsset(path))); }
            catch (Exception error)
            { report.findings.Add(new Finding("SCAN_ERROR", path, error.Message, FindingTarget.ForAsset(path))); }
            return report;
        }

        public static ScanReport Scene(string path)
        {
            var report = new ScanReport { kind = "scene", assets = 1 };
            VisitAsset(path, root => Inspect(root, path, report.findings));
            return report;
        }

        internal static ScanReport AssetViewports(string path, DeviceViewport[] profiles)
        {
            var report = new ScanReport { kind = "simulated-editor-viewport" };
            VisitAsset(path, root =>
            {
                foreach (var canvas in root.GetComponentsInChildren<Canvas>()
                    .Where(canvas => canvas.isRootCanvas && canvas.isActiveAndEnabled))
                foreach (var profile in profiles)
                {
                    var scan = Viewport((RectTransform)canvas.transform, profile);
                    report.assets += scan.assets;
                    foreach (var item in scan.findings)
                        item.location = $"{path} / {profile.name} / {item.location}";
                    report.findings.AddRange(scan.findings);
                }
            });
            return report;
        }

        static void VisitAsset(string path, Action<GameObject> visit)
        {
            if (!path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase))
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (!prefab) throw new System.IO.FileNotFoundException("AssetDatabase returned no prefab object.");
                visit(prefab);
                return;
            }
            var scene = EditorSceneManager.OpenPreviewScene(path);
            try
            {
                if (!scene.IsValid()) throw new InvalidOperationException("Unity could not open the preview scene.");
                foreach (var root in scene.GetRootGameObjects()) visit(root);
            }
            finally { if (scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene); }
        }

        public static void Inspect(GameObject root, string asset, List<Finding> findings)
        {
            foreach (var item in root.GetComponentsInChildren<Transform>(true))
            {
                var location = asset + "::" + AnimationUtility.CalculateTransformPath(item, root.transform);
                FindingTarget target = null;
                void Add(string code, string detail) => findings.Add(new Finding(code, location, detail,
                    target ??= FindingTarget.ForObject(item.gameObject)));
                var missing = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(item.gameObject);
                if (missing > 0) Add("MISSING_SCRIPT", missing.ToString());
                foreach (var component in item.GetComponents<Component>())
                {
                    if (!component) continue;
                    using var serialized = new SerializedObject(component);
                    var property = serialized.GetIterator();
                    while (property.Next(true))
                    {
                        if (property.propertyType == SerializedPropertyType.ObjectReference &&
                            !property.objectReferenceValue && property.objectReferenceInstanceIDValue != 0)
                            Add("BROKEN_REFERENCE", component.GetType().Name + "." + property.propertyPath);
                    }
                    if (component is TMP_Text tmp && !tmp.font)
                        Add("TMP_FONT_MISSING", "Text has no font assigned.");
                    if (component is Canvas) Add("CANVAS_DISCOVERED", "UI canvas");
                    if (component is CanvasScaler scaler)
                    {
                        Add("UI_SCALER_DISCOVERED", "Canvas Scaler");
                        if (PrefabUiRepair.HasInvalidResolution(scaler))
                            Add("UI_SCALER_INVALID_REFERENCE", $"Invalid Scale With Screen Size reference resolution {scaler.referenceResolution}.");
                    }
                    if (component is ScrollRect) Add("SCROLL_VIEW_DISCOVERED", "uGUI scroll view");
                    if (component.GetType().FullName == "UnityEngine.UIElements.UIDocument")
                        Add("UI_DOCUMENT_DISCOVERED", "UI Toolkit document");
                }
            }
        }

        public static ScanReport Viewport(RectTransform canvas, DeviceViewport profile)
        {
            var result = new ScanReport { kind = "simulated-editor-viewport", assets = 1 };
            var preview = EditorSceneManager.NewPreviewScene();
            try
            {
                var clone = (GameObject)UnityEngine.Object.Instantiate(canvas.gameObject, preview);
                var layout = clone.GetComponent<RectTransform>();
                var originalObjects = new Dictionary<Transform, GameObject>();
                PairHierarchy(canvas, layout, originalObjects);
                foreach (var item in clone.GetComponentsInChildren<Canvas>(true)) item.renderMode = RenderMode.WorldSpace;
                layout.localScale = Vector3.one;
                layout.rotation = Quaternion.identity;
                layout.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, profile.width);
                layout.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, profile.height);
                LayoutRebuilder.ForceRebuildLayoutImmediate(layout);
                Canvas.ForceUpdateCanvases();
                var viewport = new Rect(0, 0, profile.width, profile.height);
                var safe = Rect.MinMaxRect(profile.left, profile.bottom, profile.width - profile.right, profile.height - profile.top);
                var controls = new List<(Graphic graphic, Rect rect)>();
                foreach (var graphic in clone.GetComponentsInChildren<Graphic>())
                {
                    if (!graphic.isActiveAndEnabled || graphic.color.a <= 0) continue;
                    FindingTarget target = null;
                    void Add(string code, string detail)
                    {
                        if (target == null && originalObjects.TryGetValue(graphic.transform, out var original) && original)
                            target = FindingTarget.ForObject(original);
                        result.findings.Add(new Finding(code, graphic.name, detail, target));
                    }
                    var rect = BoundsIn(graphic.rectTransform, layout);
                    if (!Contains(viewport, rect)) Add("UI_OVERFLOW", profile.name);
                    var control = graphic.GetComponentInParent<Selectable>();
                    if (graphic.raycastTarget && control && control.IsInteractable() && control.targetGraphic == graphic)
                    {
                        if (!Contains(safe, rect)) Add("SAFE_AREA", profile.name);
                        foreach (var region in profile.hinges)
                            if (rect.Overlaps(region.Bounds))
                                Add("FOLD_HINGE", profile.name + " / " + region.name);
                        foreach (var region in profile.cutouts ?? Array.Empty<ViewportHinge>())
                            if (rect.Overlaps(region.Bounds)) Add("DISPLAY_CUTOUT", profile.name + " / " + region.name);
                        foreach (var other in controls)
                            if (rect.Overlaps(other.rect) && !AllowsOverlap(profile, layout, graphic.transform, other.graphic.transform))
                                Add("UI_OVERLAP", other.graphic.name);
                        controls.Add((graphic, rect));
                    }
                    if (graphic is TMP_Text text && text.font)
                    {
                        text.ForceMeshUpdate();
                        if (text.isTextOverflowing) Add("TMP_OVERFLOW", profile.name);
                    }
                }
                return result;
            }
            finally { EditorSceneManager.ClosePreviewScene(preview); }
        }

        static bool AllowsOverlap(DeviceViewport profile, Transform root, Transform first, Transform second)
        {
            if (profile.allowedOverlaps == null || profile.allowedOverlaps.Length == 0) return false;
            var a = IndexPath(root, first);
            var b = IndexPath(root, second);
            return profile.allowedOverlaps.Any(pair => pair != null &&
                ((pair.first == a && pair.second == b) || (pair.first == b && pair.second == a)));
        }

        static string IndexPath(Transform root, Transform item)
        {
            var indices = new Stack<int>();
            for (; item != root; item = item.parent) indices.Push(item.GetSiblingIndex());
            return string.Join("/", indices);
        }

        static void PairHierarchy(Transform original, Transform clone, Dictionary<Transform, GameObject> sources)
        {
            sources.Add(clone, original.gameObject);
            if (original.childCount != clone.childCount) return;
            for (var index = 0; index < original.childCount; index++)
            {
                var source = original.GetChild(index);
                var copy = clone.GetChild(index);
                if (source.name == copy.name) PairHierarchy(source, copy, sources);
            }
        }

        static bool Contains(Rect region, Rect rect) =>
            rect.xMin >= region.xMin - .5f && rect.yMin >= region.yMin - .5f &&
            rect.xMax <= region.xMax + .5f && rect.yMax <= region.yMax + .5f;

        static Rect BoundsIn(RectTransform item, RectTransform root)
        {
            var corners = new Vector3[4];
            item.GetWorldCorners(corners);
            var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            var max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            foreach (var corner in corners)
            {
                var local = (Vector2)root.InverseTransformPoint(corner) - root.rect.min;
                min = Vector2.Min(min, local);
                max = Vector2.Max(max, local);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }
    }

    [Serializable]
    public sealed class DeviceViewport
    {
        public string name;
        public int width, height, left, top, right, bottom;
        public ViewportHinge[] hinges = Array.Empty<ViewportHinge>();
        public ViewportHinge[] cutouts = Array.Empty<ViewportHinge>();
        public ViewportOverlap[] allowedOverlaps = Array.Empty<ViewportOverlap>();
        public string coverage;
    }

    [Serializable]
    public sealed class ViewportHinge
    {
        public string name;
        public int x, y, width, height;
        public Rect Bounds => new(x, y, width, height);
    }

    [Serializable]
    public sealed class ViewportOverlap { public string first, second; }
}
