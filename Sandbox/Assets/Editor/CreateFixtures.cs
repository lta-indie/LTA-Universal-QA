using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace LTA.UniversalQA.Sandbox
{
    public static class CreateFixtures
    {
        const string Folder = "Assets/LTAQAFixtures";

        public static void Generate()
        {
            if (!Directory.Exists(Folder)) AssetDatabase.CreateFolder("Assets", "LTAQAFixtures");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("FixtureCanvas", typeof(RectTransform), typeof(Canvas));
            root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            root.GetComponent<RectTransform>().sizeDelta = new Vector2(400, 800);
            MakeButton(root.transform, "Button A", new Vector2(0, 0));
            MakeButton(root.transform, "Overlapping Button", new Vector2(12, 0));
            MakeButton(root.transform, "Offscreen Button", new Vector2(215, 0));
            var camera = new GameObject("Fixture Camera", typeof(Camera));
            camera.transform.position = new Vector3(0, 0, -10);
            camera.GetComponent<Camera>().orthographic = true;
            camera.GetComponent<Camera>().orthographicSize = 420;
            var path = Folder + "/LayoutDefects.unity";
            if (!EditorSceneManager.SaveScene(scene, path)) throw new IOException("Could not save sandbox scene.");
            if (!PrefabUtility.SaveAsPrefabAsset(root, Folder + "/LayoutDefects.prefab"))
                throw new IOException("Could not save sandbox prefab.");
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(path, true) };
            PlayerSettings.SetScriptingDefineSymbols(NamedBuildTarget.Standalone, "LTA_QA_RUNTIME");
            AssetDatabase.SaveAssets();
        }

        static void MakeButton(Transform parent, string name, Vector2 position)
        {
            var child = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            child.transform.SetParent(parent, false);
            var rect = child.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(90, 48);
            rect.anchoredPosition = position;
            child.GetComponent<Button>().targetGraphic = child.GetComponent<Image>();
        }
    }
}
