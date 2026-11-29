using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace LTA.UniversalQA.Sandbox
{
    public sealed class FixtureInteractionTests
    {
        [UnityTest]
        public IEnumerator SandboxSceneLoadsAndDispatchesItsButtonEvent()
        {
            var load = SceneManager.LoadSceneAsync("LayoutDefects", LoadSceneMode.Additive);
            Assert.That(load, Is.Not.Null);
            yield return load;

            var scene = SceneManager.GetSceneByName("LayoutDefects");
            try
            {
                Assert.That(scene.isLoaded);
                var canvas = System.Array.Find(scene.GetRootGameObjects(), root => root.GetComponent<Canvas>());
                Assert.That(canvas, Is.Not.Null);
                var button = canvas.transform.Find("Button A").GetComponent<Button>();
                var fired = 0;
                button.onClick.AddListener(() => fired++);
                button.onClick.Invoke();
                Assert.That(fired, Is.EqualTo(1));
            }
            finally { SceneManager.UnloadSceneAsync(scene); }
        }
    }
}
