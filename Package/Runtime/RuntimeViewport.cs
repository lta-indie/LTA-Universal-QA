using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LTA.UniversalQA
{
    public sealed class RuntimeViewport : IDisposable
    {
        readonly Camera camera;
        readonly RectTransform canvas;
        readonly RectTransform safeArea;
        readonly RenderTexture originalTarget;
        readonly float originalSize, originalAspect;
        readonly Vector2 originalCanvasSize, originalSafeMin, originalSafeMax;
        RectInt[] exclusions = Array.Empty<RectInt>();
        RenderTexture target;
        bool disposed;

        public Vector2Int Size { get; private set; }
        public RectInt SafePixels { get; private set; }
        public static bool CanCapture => SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null &&
            GraphicsSettings.currentRenderPipeline == null;

        // Uses a dedicated, disabled camera and a pixel-scaled world-space QA canvas.
        public RuntimeViewport(Camera camera, Canvas canvas, RectTransform safeArea)
        {
            if (!camera || !canvas || !safeArea || safeArea.parent != canvas.transform ||
                !camera.orthographic || camera.enabled || canvas.renderMode != RenderMode.WorldSpace ||
                canvas.worldCamera != camera)
                throw new ArgumentException("A disabled orthographic camera, world-space canvas and direct safe-area child are required.");
            this.camera = camera;
            this.canvas = (RectTransform)canvas.transform;
            this.safeArea = safeArea;
            originalTarget = camera.targetTexture;
            originalSize = camera.orthographicSize;
            originalAspect = camera.aspect;
            originalCanvasSize = this.canvas.sizeDelta;
            originalSafeMin = safeArea.offsetMin;
            originalSafeMax = safeArea.offsetMax;
            if (safeArea.anchorMin != Vector2.zero || safeArea.anchorMax != Vector2.one || this.canvas.pivot != new Vector2(.5f, .5f))
                throw new ArgumentException("The canvas needs a centered pivot and the safe-area child must stretch in both directions.");
        }

        public void Resize(Vector2Int size, RectInt safePixels, IReadOnlyList<RectInt> blockedRegions = null)
        {
            ThrowIfDisposed();
            var bounds = new RectInt(0, 0, size.x, size.y);
            if (!Fits(bounds, safePixels)) throw new ArgumentOutOfRangeException(nameof(safePixels));
            var regions = new RectInt[blockedRegions?.Count ?? 0];
            for (var i = 0; i < regions.Length; i++)
            {
                if (!Fits(bounds, blockedRegions[i])) throw new ArgumentOutOfRangeException(nameof(blockedRegions));
                regions[i] = blockedRegions[i];
            }

            if (target == null || Size != size)
            {
                var next = new RenderTexture(size.x, size.y, 24, RenderTextureFormat.ARGB32)
                { name = "LTA QA viewport", antiAliasing = 1 };
                camera.targetTexture = next;
                Release(target);
                target = next;
            }
            Size = size;
            SafePixels = safePixels;
            exclusions = regions;
            camera.orthographicSize = size.y * .5f;
            camera.aspect = (float)size.x / size.y;
            canvas.sizeDelta = size;
            safeArea.offsetMin = new Vector2(safePixels.xMin, safePixels.yMin);
            safeArea.offsetMax = new Vector2(safePixels.xMax - size.x, safePixels.yMax - size.y);
            Canvas.ForceUpdateCanvases();
        }

        public Vector2 PixelAt(Vector3 worldPosition) => RectTransformUtility.WorldToScreenPoint(camera, worldPosition);

        public bool IsUsable(RectInt control)
        {
            if (!Fits(SafePixels, control)) return false;
            foreach (var blocked in exclusions)
                if (blocked.Overlaps(control)) return false;
            return true;
        }

        public Texture2D Capture()
        {
            ThrowIfDisposed();
            if (!CanCapture) throw new NotSupportedException("Capture requires a graphics device and the Built-in Render Pipeline.");
            if (target == null || (!target.IsCreated() && !target.Create()))
                throw new InvalidOperationException("The viewport render texture is unavailable.");

            var previous = RenderTexture.active;
            var screenshot = new Texture2D(Size.x, Size.y, TextureFormat.RGBA32, false);
            try
            {
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = target;
                screenshot.ReadPixels(new Rect(0, 0, Size.x, Size.y), 0, 0, false);
                screenshot.Apply(false);
                return screenshot;
            }
            catch
            {
                UnityEngine.Object.Destroy(screenshot);
                throw;
            }
            finally { RenderTexture.active = previous; }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (camera)
            {
                camera.targetTexture = originalTarget;
                camera.orthographicSize = originalSize;
                camera.aspect = originalAspect;
            }
            if (canvas) canvas.sizeDelta = originalCanvasSize;
            if (safeArea)
            {
                safeArea.offsetMin = originalSafeMin;
                safeArea.offsetMax = originalSafeMax;
            }
            Release(target);
        }

        void ThrowIfDisposed()
        {
            if (disposed) throw new ObjectDisposedException(nameof(RuntimeViewport));
        }

        static bool Fits(RectInt outer, RectInt inner) => inner.width > 0 && inner.height > 0 &&
            inner.xMin >= outer.xMin && inner.yMin >= outer.yMin && inner.xMax <= outer.xMax && inner.yMax <= outer.yMax;

        static void Release(RenderTexture texture)
        {
            if (!texture) return;
            texture.Release();
            UnityEngine.Object.Destroy(texture);
        }
    }
}
