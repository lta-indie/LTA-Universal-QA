using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace LTA.UniversalQA.Sandbox
{
    public sealed class InputCompatibilityTests
    {
        [Test, Category("LTA.Input")]
        public void ConnectionAndNoisePreserveActiveInputAndGameplayLock()
        {
            var input = new QaInputTracker { Preferred = QaInputMethod.Touch };
            input.Observe(new QaInputFrame { connected = QaInputMethod.Gamepad, gamepadStick = .1f, mouseDelta = Vector2.one });
            Assert.That(input.Connected, Is.EqualTo(QaInputMethod.Gamepad));
            Assert.That(input.Effective, Is.EqualTo(QaInputMethod.Touch));
            input.Observe(new QaInputFrame { buttons = QaInputMethod.Gamepad | QaInputMethod.KeyboardMouse });
            Assert.That(input.IsHybrid, Is.True);
            Assert.That(QaHudValidation.CanHide(false, input.Effective, QaInputMethod.Gamepad), Is.False);
            input.GameplayLock = QaInputMethod.Gamepad;
            input.Observe(new QaInputFrame { buttons = QaInputMethod.Touch });
            Assert.That(input.Active, Is.EqualTo(QaInputMethod.Touch));
            Assert.That(input.Effective, Is.EqualTo(QaInputMethod.Gamepad));
            Assert.That(QaHudValidation.CanHide(false, input.Effective, QaInputMethod.Gamepad), Is.True);
            Assert.That(QaHudValidation.CanHide(true, input.Effective, QaInputMethod.Gamepad), Is.False);
        }

        [Test, Category("LTA.Input")]
        public void RealSelectableNavigationFindsAnExitAndDetectsDisabledPath()
        {
            var root = new GameObject("QA navigation screen", typeof(RectTransform), typeof(Canvas));
            try
            {
                var start = AddButton(root.transform);
                var exit = AddButton(root.transform);
                start.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnDown = exit };
                Assert.That(QaHudValidation.HasNavigationExit(root.transform, start, new[] { exit }), Is.True);
                exit.interactable = false;
                Assert.That(QaHudValidation.HasNavigationExit(root.transform, start, new[] { exit }), Is.False);
                Assert.That(QaHudValidation.HasNavigationExit(root.transform, null, new[] { exit }), Is.False);
            }
            finally { Object.Destroy(root); }
        }

        [Test, Category("LTA.Input")]
        public void ReadsConfiguredLegacyInputBackend()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            Assert.That(QaLegacyInput.TryRead(out _), Is.True);
#else
            Assert.That(QaLegacyInput.TryRead(out _), Is.False);
#endif
        }

        static Button AddButton(Transform parent)
        {
            var item = new GameObject("QA control", typeof(RectTransform), typeof(Image), typeof(Button));
            item.transform.SetParent(parent, false);
            return item.GetComponent<Button>();
        }
    }
}
