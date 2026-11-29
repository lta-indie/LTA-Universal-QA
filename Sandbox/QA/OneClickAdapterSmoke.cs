// Copy into the dedicated PlayMode test assembly in the clean smoke project.
#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace LTA.UniversalQA
{
    public sealed class OneClickAdapterSmoke
    {
        [UnityTest]
        public IEnumerator SavedAdapterSceneLoadsAnActiveRuntimeCanvas()
        {
            var path = SessionState.GetString("LTA.UniversalQA.GameAdapterScenePath", "");
            Assert.That(path, Does.StartWith("Assets/LtaQaAdapter-"));
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Additive));
            var scene = SceneManager.GetSceneByPath(path);
            try
            {
                Assert.That(scene.isLoaded, Is.True);
                Assert.That(scene.GetRootGameObjects()[0].GetComponent<Canvas>().isActiveAndEnabled, Is.True);
            }
            finally
            {
                if (scene.isLoaded) SceneManager.UnloadSceneAsync(scene);
            }
        }
    }
}
#endif
