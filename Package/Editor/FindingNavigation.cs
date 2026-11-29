using System;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

[assembly: InternalsVisibleTo("LTA.UniversalQA.Sandbox.EditMode.Tests")]

namespace LTA.UniversalQA
{
    [Serializable]
    public sealed class FindingTarget
    {
        public string assetGuid;
        public string objectId;
        [NonSerialized] internal GameObject liveObject;

        internal static FindingTarget ForAsset(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            var guid = AssetDatabase.AssetPathToGUID(path, AssetPathToGUIDOptions.OnlyExistingAssets);
            return string.IsNullOrEmpty(guid) ? null : new FindingTarget { assetGuid = guid };
        }

        internal static FindingTarget ForObject(GameObject gameObject)
        {
            var persistent = EditorUtility.IsPersistent(gameObject);
            var prefabStage = persistent ? null : PrefabStageUtility.GetPrefabStage(gameObject);
            var path = persistent ? AssetDatabase.GetAssetPath(gameObject) : prefabStage?.assetPath ?? gameObject.scene.path;
            var target = ForAsset(path);
            if (target != null)
            {
                var id = GlobalObjectId.GetGlobalObjectIdSlow(gameObject);
                if (id.assetGUID.ToString() == target.assetGuid && id.targetObjectId != 0) target.objectId = id.ToString();
            }
            if (!persistent && (prefabStage != null || !EditorSceneManager.IsPreviewSceneObject(gameObject)))
            {
                target ??= new FindingTarget();
                target.liveObject = gameObject;
            }
            return target;
        }
    }

    internal static class FindingNavigation
    {
        const string MissingAsset = "The asset is unavailable. Restore it or run the scan again.";
        const string MissingObject = "The GameObject is unavailable. Run the scan again to refresh the finding.";
        const string DirtyPrefabStage = "Save or close the current Prefab Mode before selecting this GameObject.";

        internal static bool HasAsset(FindingTarget target) => !string.IsNullOrEmpty(target?.assetGuid);

        internal static bool HasObject(FindingTarget target) => target != null &&
            (target.liveObject || !string.IsNullOrEmpty(target.objectId));

        internal static string SelectAsset(FindingTarget target)
        {
            var path = AssetPath(target);
            return string.IsNullOrEmpty(path) ? MissingAsset : Select(AssetDatabase.LoadMainAssetAtPath(path), MissingAsset);
        }

        internal static string SelectObject(FindingTarget target)
        {
            if (target == null) return MissingObject;
            var current = PrefabStageUtility.GetCurrentPrefabStage();
            if (target.liveObject && PrefabStageUtility.GetPrefabStage(target.liveObject) == current)
                return Select(target.liveObject, MissingObject);
            if (!GlobalObjectId.TryParse(target.objectId ?? "", out var id) || id.assetGUID.ToString() != target.assetGuid)
                return MissingObject;

            var path = AssetPath(target);
            if (string.IsNullOrEmpty(path)) return MissingAsset;
            if (path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase)) return SelectSceneObject(path, id, current);
            if (path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)) return SelectPrefabObject(path, id, current);
            return Select(GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id) as GameObject, MissingObject);
        }

        static string AssetPath(FindingTarget target) => HasAsset(target) ? AssetDatabase.GUIDToAssetPath(target.assetGuid) : null;

        static string SelectSceneObject(string path, GlobalObjectId id, PrefabStage current)
        {
            var scene = SceneManager.GetSceneByPath(path);
            var needsLoading = !scene.IsValid() || !scene.isLoaded;
            if ((needsLoading || current != null) && EditorApplication.isPlayingOrWillChangePlaymode)
                return "Stop Play Mode to open this scene.";
            if (current != null)
            {
                if (current.scene.isDirty) return DirtyPrefabStage;
                StageUtility.GoToMainStage();
            }
            if (needsLoading) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            var gameObject = GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id) as GameObject;
            if (gameObject && gameObject.scene == scene) return Select(gameObject, MissingObject);
            if (needsLoading && scene.IsValid() && !scene.isDirty) EditorSceneManager.CloseScene(scene, true);
            return MissingObject;
        }

        static string SelectPrefabObject(string path, GlobalObjectId id, PrefabStage current)
        {
            if (current == null || current.assetPath != path)
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) return "Stop Play Mode to open this prefab.";
                if (current != null && current.scene.isDirty) return DirtyPrefabStage;
                current = PrefabStageUtility.OpenPrefab(path);
            }
            if (current == null || !current.prefabContentsRoot) return MissingAsset;

            // Prefab Mode uses scene identifiers, including separate IDs for nested prefab instances.
            var objects = current.prefabContentsRoot.GetComponentsInChildren<Transform>(true)
                .Select(item => (Object)item.gameObject).ToArray();
            var ids = new GlobalObjectId[objects.Length];
            GlobalObjectId.GetGlobalObjectIdsSlow(objects, ids);
            Object match = null;
            for (var index = 0; index < ids.Length; index++)
            {
                if (!MatchesPrefabObject(id, ids[index])) continue;
                if (match) return MissingObject;
                match = objects[index];
            }
            return Select(match, MissingObject);
        }

        static bool MatchesPrefabObject(GlobalObjectId saved, GlobalObjectId staged)
        {
            if (!saved.assetGUID.Equals(staged.assetGUID)) return false;
            if (saved.identifierType == staged.identifierType || saved.targetPrefabId != 0 || staged.targetPrefabId == 0)
                return saved.targetObjectId == staged.targetObjectId && saved.targetPrefabId == staged.targetPrefabId;

            // Unity 6000.3 combines the nested object's ID and its instance ID in the imported prefab's file ID.
            return saved.targetObjectId == (staged.targetObjectId ^ staged.targetPrefabId);
        }

        static string Select(Object target, string message)
        {
            if (!target) return message;
            Selection.activeObject = target;
            EditorGUIUtility.PingObject(target);
            return null;
        }
    }
}
