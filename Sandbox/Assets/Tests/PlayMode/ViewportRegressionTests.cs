using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace LTA.UniversalQA.Sandbox
{
    public sealed class ViewportRegressionTests
    {
        static readonly Vector2Int[] RatioUnits =
        {
            new(1, 1), new(5, 4), new(4, 3), new(3, 2), new(16, 10), new(16, 9), new(18, 9), new(37, 18),
            new(19, 9), new(39, 18), new(20, 9), new(21, 9), new(22, 9), new(23, 9), new(24, 9), new(32, 9)
        };

        [UnityTest]
        public IEnumerator ResizesTheSameCanvasAcrossRequiredRatiosAndRestoresLayout()
        {
            using var stage = new Stage();
            var originalSize = stage.Canvas.sizeDelta;
            var canvasId = stage.Canvas.GetInstanceID();
            var observed = new HashSet<Vector2Int>();
            foreach (var units in RatioUnits)
            {
                var multiple = Mathf.CeilToInt(192f / units.y);
                var landscape = units * multiple;
                foreach (var size in new[] { landscape, new Vector2Int(landscape.y, landscape.x) }.Distinct())
                {
                    stage.Resize(size);
                    yield return null;
                    Assert.That(stage.Canvas.GetInstanceID(), Is.EqualTo(canvasId));
                    Assert.That(stage.Camera.aspect, Is.EqualTo((float)size.x / size.y).Within(.0001f));
                    Assert.That(stage.Canvas.rect.size, Is.EqualTo((Vector2)size));
                    Assert.That(stage.Viewport.IsUsable(stage.Pixels(stage.ButtonRect)), Is.True, size.ToString());
                    observed.Add(size);
                }
            }
            Assert.That(observed.Count, Is.EqualTo(31));
            stage.Resize(new Vector2Int(451, 307), true);
            yield return null;
            Assert.That(stage.Viewport.IsUsable(new RectInt(150, 100, 10, 10)), Is.False, "first hinge");
            Assert.That(stage.Viewport.IsUsable(new RectInt(300, 100, 10, 10)), Is.False, "second hinge");
            Assert.That(stage.Viewport.IsUsable(stage.Pixels(stage.ButtonRect)), Is.True);
            Assert.Throws<ArgumentOutOfRangeException>(() => stage.Viewport.Resize(new Vector2Int(451, 307), new RectInt(-1, 0, 50, 50)));
            Assert.That(stage.Viewport.Size, Is.EqualTo(new Vector2Int(451, 307)));
            stage.Viewport.Dispose();
            Assert.That(stage.Canvas.sizeDelta, Is.EqualTo(originalSize));
            Assert.That(stage.Camera.targetTexture, Is.Null);
        }

        [UnityTest, Category(VisualRegression.Category)]
        public IEnumerator RaycastsBlockClicksAndPointerStateSurvivesResizeAndDrag()
        {
            RequireGraphics();
            using var stage = new Stage();
            stage.Resize(new Vector2Int(216, 384));
            yield return null;
            stage.Render();
            var portraitButton = stage.Center(stage.ButtonRect);
            stage.Click(portraitButton);
            Assert.That(stage.Clicks, Is.EqualTo(1), "uGUI should route the click to the Button.");

            stage.Send(portraitButton, true);
            stage.Pointer.Cancel(stage.Module);
            stage.Resize(new Vector2Int(384, 216));
            yield return null;
            stage.Render();
            var landscapeButton = stage.Center(stage.ButtonRect);
            stage.Send(landscapeButton, false);
            stage.Click(portraitButton);
            Assert.That(stage.Clicks, Is.EqualTo(1), "No click may use a held pointer or the old hit position.");

            stage.Blocker.SetActive(true);
            stage.Render();
            stage.Click(landscapeButton);
            Assert.That(stage.Clicks, Is.EqualTo(1), "The overlay should intercept the raycast.");
            stage.Blocker.SetActive(false);
            stage.Render();
            stage.Click(landscapeButton);
            Assert.That(stage.Clicks, Is.EqualTo(2), "The same Button and listener must work after resizing.");

            var drag = stage.Center(stage.DragRect);
            stage.Send(drag, true);
            stage.Send(drag + new Vector2(36, 12), true);
            stage.Send(drag + new Vector2(60, 18), true);
            stage.Send(drag + new Vector2(60, 18), false);
            Assert.That(stage.DragEvents, Is.EqualTo(new[] { "begin", "move", "move", "end" }));
            Assert.That(stage.Clicks, Is.EqualTo(2));
        }

        [UnityTest, Category(VisualRegression.Category)]
        public IEnumerator CompareRenderedViewsAndDetectAnIntentionalVisualRegression()
        {
            RequireGraphics();
            using var stage = new Stage();
            var baseline = Path.GetFullPath(Path.Combine(Application.dataPath, "../QA/Baselines"));
            var output = VisualRegression.OutputDirectory();
            var results = new List<VisualRegression.Result>();
            foreach (var (name, size, fold) in new[]
            {
                ("portrait", new Vector2Int(216, 384), false), ("landscape", new Vector2Int(384, 216), false),
                ("square", new Vector2Int(320, 320), false), ("dual-hinge", new Vector2Int(480, 320), true),
                ("ultrawide", new Vector2Int(640, 180), false)
            })
            {
                yield return VisualRegression.CompareScreen(new ViewportScreen(name, stage, size, fold),
                    Path.Combine(baseline, name + ".png"), output, results.Add);
            }
            Assert.That(results.Where(result => result.status != "PASS").Select(result => result.caseId + "=" + result.status).ToArray(),
                Is.Empty, "Review actual PNGs and their reports in " + output);

            stage.Resize(new Vector2Int(216, 384));
            stage.Header.color = new Color32(236, 63, 107, 255);
            yield return null;
            var rejected = Compare("intentional-regression", stage, Path.Combine(baseline, "portrait.png"), output);
            Assert.That(rejected.status, Is.EqualTo("REGRESSION"));
            Assert.That(rejected.changedRatio, Is.GreaterThan(.02f));
        }

        static VisualRegression.Result Compare(string name, Stage stage, string baseline, string output)
        {
            var image = stage.Viewport.Capture();
            try
            {
                var result = VisualRegression.Compare(name, image, baseline, output);
                var button = stage.Center(stage.ButtonRect);
                var panel = image.GetPixel(Mathf.RoundToInt(button.x), Mathf.RoundToInt(button.y));
                Assert.That(panel.g, Is.GreaterThan(.45f), $"Capture {name} should include the rendered green button at {button}.");
                return result;
            }
            finally { Object.Destroy(image); }
        }

        static void RequireGraphics()
        {
            if (!RuntimeViewport.CanCapture) Assert.Ignore("Use a graphics-enabled Built-in Render Pipeline Editor for this suite.");
        }

        sealed class ViewportScreen : IQaScreenScenario
        {
            readonly Stage stage;
            readonly Vector2Int size;
            readonly bool fold;
            public string Id { get; }
            public bool IsReady => stage.Viewport.Size == size && stage.ButtonRect.gameObject.activeInHierarchy;

            public ViewportScreen(string id, Stage stage, Vector2Int size, bool fold)
            { Id = id; this.stage = stage; this.size = size; this.fold = fold; }

            public IEnumerator Navigate()
            {
                stage.Resize(size, fold);
                yield return null;
            }

            public Texture2D Capture()
            {
                var image = stage.Viewport.Capture();
                var button = stage.Center(stage.ButtonRect);
                var panel = image.GetPixel(Mathf.RoundToInt(button.x), Mathf.RoundToInt(button.y));
                if (panel.g > .45f) return image;
                Object.Destroy(image);
                throw new AssertionException($"Capture {Id} should include the rendered green button at {button}.");
            }
        }

        sealed class Stage : IDisposable
        {
            const int Layer = 29;
            readonly GameObject root = new("Disposable QA viewport stage");
            readonly EventSystem previous = EventSystem.current;
            readonly EventSystem events;
            readonly RectTransform[] hinges = new RectTransform[2];
            public readonly Camera Camera;
            public readonly RectTransform Canvas, ButtonRect, DragRect;
            public readonly Image Header;
            public readonly GameObject Blocker;
            public readonly RuntimeViewport Viewport;
            public readonly QaPointerInput Pointer;
            public readonly StandaloneInputModule Module;
            public readonly List<string> DragEvents = new();
            public int Clicks { get; private set; }

            public Stage()
            {
                var camera = new GameObject("QA Camera", typeof(Camera));
                camera.transform.SetParent(root.transform, false);
                Camera = camera.GetComponent<Camera>();
                Camera.enabled = false;
                Camera.orthographic = true;
                Camera.clearFlags = CameraClearFlags.SolidColor;
                Camera.backgroundColor = new Color32(14, 23, 36, 255);
                Camera.cullingMask = 1 << Layer;
                camera.transform.localPosition = new Vector3(0, 0, -10);

                Canvas = Rect("QA Canvas", root.transform, new Vector2(.5f,.5f), new Vector2(.5f,.5f));
                Canvas.sizeDelta = new Vector2(100, 100);
                var canvas = Canvas.gameObject.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.worldCamera = Camera;
                Canvas.gameObject.AddComponent<GraphicRaycaster>();

                var safe = Rect("Safe viewport", Canvas, Vector2.zero, Vector2.one);
                Image(safe, new Color32(33, 47, 66, 255));
                Header = Image(Rect("HUD", safe, new Vector2(0, 1), Vector2.one), new Color32(37, 130, 156, 255));
                Header.rectTransform.offsetMin = new Vector2(0, -28);
                Header.rectTransform.offsetMax = Vector2.zero;
                var content = Rect("Playfield", safe, new Vector2(0, .28f), new Vector2(1, .76f));
                content.offsetMin = new Vector2(14, 0);
                content.offsetMax = new Vector2(-14, 0);
                Image(content, new Color32(57, 78, 108, 255));
                var tile = Rect("Player tile", content, new Vector2(.42f, .35f), new Vector2(.42f, .35f));
                tile.sizeDelta = new Vector2(24, 24);
                Image(tile, new Color32(246, 185, 82, 255));

                ButtonRect = Rect("Action", safe, new Vector2(1, 0), new Vector2(1, 0));
                ButtonRect.pivot = new Vector2(1, 0);
                ButtonRect.anchoredPosition = new Vector2(-12, 10);
                ButtonRect.sizeDelta = new Vector2(78, 34);
                var button = ButtonRect.gameObject.AddComponent<Button>();
                button.targetGraphic = Image(ButtonRect, new Color32(68, 206, 143, 255), true);
                button.transition = Selectable.Transition.None;
                button.onClick.AddListener(() => Clicks++);

                DragRect = Rect("Drag target", safe, Vector2.zero, Vector2.zero);
                DragRect.pivot = Vector2.zero;
                DragRect.anchoredPosition = new Vector2(12, 10);
                DragRect.sizeDelta = new Vector2(42, 34);
                Image(DragRect, new Color32(127, 107, 214, 255), true);
                var trigger = DragRect.gameObject.AddComponent<EventTrigger>();
                RecordDrag(trigger, EventTriggerType.BeginDrag, "begin");
                RecordDrag(trigger, EventTriggerType.Drag, "move");
                RecordDrag(trigger, EventTriggerType.EndDrag, "end");

                Blocker = Rect("Occluding layer", safe, ButtonRect.anchorMin, ButtonRect.anchorMax).gameObject;
                Image((RectTransform)Blocker.transform, new Color32(200, 60, 125, 255), true);
                var blockerRect = (RectTransform)Blocker.transform;
                blockerRect.pivot = ButtonRect.pivot;
                blockerRect.anchoredPosition = ButtonRect.anchoredPosition;
                blockerRect.sizeDelta = ButtonRect.sizeDelta;
                Blocker.SetActive(false);

                for (var i = 0; i < hinges.Length; i++)
                {
                    hinges[i] = Rect("Hinge " + i, Canvas, Vector2.zero, Vector2.zero);
                    hinges[i].pivot = Vector2.zero;
                    Image(hinges[i], new Color32(14, 23, 36, 255), true);
                }
                var input = new GameObject("QA Input");
                input.transform.SetParent(root.transform, false);
                events = input.AddComponent<EventSystem>();
                events.sendNavigationEvents = false;
                Pointer = input.AddComponent<QaPointerInput>();
                Module = input.AddComponent<StandaloneInputModule>();
                Module.inputOverride = Pointer;
                Module.forceModuleActive = true;
                EventSystem.current = events;
                Viewport = new RuntimeViewport(Camera, canvas, safe);
            }

            public void Resize(Vector2Int size, bool fold = false)
            {
                var regions = fold ? new[] { new RectInt(size.x / 3, 0, 12, size.y), new RectInt(size.x * 2 / 3, 0, 12, size.y) } : Array.Empty<RectInt>();
                for (var i = 0; i < hinges.Length; i++)
                {
                    hinges[i].gameObject.SetActive(fold);
                    if (!fold) continue;
                    hinges[i].anchoredPosition = regions[i].position;
                    hinges[i].sizeDelta = regions[i].size;
                }
                var top = size.y > size.x ? 34 : 12;
                Viewport.Resize(size, new RectInt(12, 12, size.x - 24, size.y - 12 - top), regions);
            }

            public RectInt Pixels(RectTransform rectangle)
            {
                var world = new Vector3[4];
                rectangle.GetWorldCorners(world);
                var min = Viewport.PixelAt(world[0]);
                var max = Viewport.PixelAt(world[2]);
                return new RectInt(Mathf.RoundToInt(min.x), Mathf.RoundToInt(min.y), Mathf.RoundToInt(max.x-min.x), Mathf.RoundToInt(max.y-min.y));
            }

            public void Render() => Object.Destroy(Viewport.Capture());
            public Vector2 Center(RectTransform rect) => Viewport.PixelAt(rect.TransformPoint(rect.rect.center));
            public void Send(Vector2 pixel, bool down) => Pointer.Send(Module, pixel, down);
            public void Click(Vector2 pixel) { Send(pixel, true); Send(pixel, false); }

            void RecordDrag(EventTrigger trigger, EventTriggerType kind, string name)
            {
                var entry = new EventTrigger.Entry { eventID = kind };
                entry.callback.AddListener(_ => DragEvents.Add(name));
                trigger.triggers.Add(entry);
            }

            static RectTransform Rect(string name, Transform parent, Vector2 min, Vector2 max)
            {
                var node = new GameObject(name, typeof(RectTransform)) { layer = Layer };
                var rect = (RectTransform)node.transform;
                rect.SetParent(parent, false);
                rect.anchorMin = min;
                rect.anchorMax = max;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                return rect;
            }

            static Image Image(RectTransform rect, Color32 color, bool raycast = false)
            {
                var graphic = rect.gameObject.AddComponent<Image>();
                graphic.color = color;
                graphic.raycastTarget = raycast;
                return graphic;
            }

            public void Dispose()
            {
                Viewport.Dispose();
                if (previous) EventSystem.current = previous;
                root.SetActive(false);
                Object.Destroy(root);
            }
        }
    }
}
