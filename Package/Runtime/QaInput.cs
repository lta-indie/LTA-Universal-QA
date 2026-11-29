using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace LTA.UniversalQA
{
    [Flags]
    public enum QaInputMethod { None = 0, Touch = 1, KeyboardMouse = 2, Gamepad = 4, XR = 8, Remote = 16 }

    public struct QaInputFrame
    {
        public QaInputMethod connected, buttons;
        public Vector2 mouseDelta;
        public float gamepadStick;
    }

    public sealed class QaInputTracker
    {
        public QaInputMethod Connected { get; private set; }
        public QaInputMethod Active { get; private set; }
        public QaInputMethod Preferred { get; set; }
        public QaInputMethod GameplayLock { get; set; }
        public QaInputMethod Effective => GameplayLock != QaInputMethod.None ? GameplayLock : Active != QaInputMethod.None ? Active : Preferred;
        public bool IsHybrid => Effective != QaInputMethod.None && (((int)Effective & ((int)Effective - 1)) != 0);

        public void Observe(QaInputFrame frame)
        {
            Connected = frame.connected;
            var activity = frame.buttons;
            if (frame.mouseDelta.sqrMagnitude >= 16 && (activity & QaInputMethod.Touch) == 0) activity |= QaInputMethod.KeyboardMouse;
            if (frame.gamepadStick >= .35f) activity |= QaInputMethod.Gamepad;
            if (activity != QaInputMethod.None) Active = activity;
        }
    }

    public static class QaLegacyInput
    {
        public static bool TryRead(out QaInputFrame frame)
        {
            frame = default;
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.touchSupported) frame.connected |= QaInputMethod.Touch;
            if (Input.mousePresent) frame.connected |= QaInputMethod.KeyboardMouse;
            foreach (var name in Input.GetJoystickNames())
                if (!string.IsNullOrEmpty(name)) { frame.connected |= QaInputMethod.Gamepad; break; }

            for (var index = 0; index < Input.touchCount; index++)
                if (Input.GetTouch(index).phase == TouchPhase.Began) frame.buttons |= QaInputMethod.Touch;
            for (var index = 0; index < 20; index++)
                if (Input.GetKeyDown(KeyCode.JoystickButton0 + index)) frame.buttons |= QaInputMethod.Gamepad;
            if (Input.touchCount == 0)
            {
                frame.mouseDelta = Input.mousePositionDelta;
                if (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(2))
                    frame.buttons |= QaInputMethod.KeyboardMouse;
            }
            // The legacy API does not expose a separate physical keyboard inventory.
            foreach (var key in KeyboardKeys)
                if (Input.GetKeyDown(key)) { frame.buttons |= QaInputMethod.KeyboardMouse; break; }
            return true;
#else
            return false;
#endif
        }

#if ENABLE_LEGACY_INPUT_MANAGER
        static readonly KeyCode[] KeyboardKeys = Array.FindAll((KeyCode[])Enum.GetValues(typeof(KeyCode)),
            key => key > KeyCode.None && key < KeyCode.Mouse0);
#endif
    }

    public static class QaHudValidation
    {
        // Only input-specific controls may be hidden, and only when every applicable method has a binding.
        public static bool CanHide(bool commonHud, QaInputMethod active, QaInputMethod alternativeBindings) =>
            !commonHud && active != QaInputMethod.None && (active & QaInputMethod.Touch) == 0 &&
            (active & alternativeBindings) == active;

        public static bool HasNavigationExit(Transform screen, Selectable first, IEnumerable<Selectable> exits)
        {
            if (!Usable(screen, first)) return false;
            var targets = new HashSet<Selectable>(exits);
            var seen = new HashSet<Selectable> { first };
            var pending = new Queue<Selectable>();
            pending.Enqueue(first);
            while (pending.Count > 0)
            {
                var current = pending.Dequeue();
                if (targets.Contains(current)) return true;
                Visit(current.FindSelectableOnLeft()); Visit(current.FindSelectableOnRight());
                Visit(current.FindSelectableOnUp()); Visit(current.FindSelectableOnDown());
            }
            return false;

            void Visit(Selectable next)
            {
                if (Usable(screen, next) && seen.Add(next)) pending.Enqueue(next);
            }
        }

        static bool Usable(Transform screen, Selectable item) => screen && item && item.isActiveAndEnabled &&
            item.IsInteractable() && item.transform.IsChildOf(screen);
    }
}
