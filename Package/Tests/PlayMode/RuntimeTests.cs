using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace LTA.UniversalQA
{
    public class RuntimeTests
    {
        [UnityTest, Category(RuntimeProbe.Category)]
        public IEnumerator FrameSamplingExercisesARealTransform()
        {
            var player = new GameObject("QA fixture actor");
            try
            {
                var report = new RuntimeEvidence();
                yield return RuntimeProbe.Sample(120, report, _ => player.transform.Translate(Vector3.right), 15);
                Assert.AreEqual(120, player.transform.position.x);
                Assert.AreEqual(120, report.frames);
                Assert.That(report.meanFrameMilliseconds, Is.GreaterThan(0));
                Assert.That(report.worstFrameMilliseconds, Is.GreaterThanOrEqualTo(report.meanFrameMilliseconds));
                if (Application.isEditor)
                    RuntimeProbe.SaveEvidence("Library/LtaUniversalQA", "package-transform-translation", report);
            }
            finally { Object.Destroy(player); }
        }

        [Test]
        public void LifecycleTransitionsInvokeTheSandboxContractInOrder()
        {
            var receiver = new Receiver();
            RuntimeProbe.SimulateLifecycle(receiver, true);
            RuntimeProbe.SimulateLifecycle(receiver, false);
            CollectionAssert.AreEqual(new[] { "focus:False", "pause:True", "pause:False", "focus:True" }, receiver.events);
        }

        [Test]
        public void ObservesUnityScreenAndLabelsTheEditorEnvironment()
        {
            var sample = RuntimeProbe.ObserveScreen();
            Assert.That(sample.width, Is.EqualTo(Screen.width));
            Assert.That(sample.height, Is.EqualTo(Screen.height));
            Assert.That(sample.safeArea, Is.EqualTo(Screen.safeArea));
            Assert.That(sample.displayCount, Is.EqualTo(Display.displays.Length));
            if (Application.isEditor) Assert.That(sample.environment, Is.EqualTo("unity-editor-play-mode"));
        }

        sealed class Receiver : IQaLifecycle
        {
            public readonly List<string> events = new();
            public void FocusChanged(bool state) => events.Add("focus:" + state);
            public void PauseChanged(bool state) => events.Add("pause:" + state);
        }
    }
}
