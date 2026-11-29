using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace LTA.UniversalQA
{
    // Drives Unity's StandaloneInputModule without using the OS pointer or invoking buttons directly.
    public sealed class QaPointerInput : BaseInput
    {
        Vector2 position;
        bool held, pressed, released;

        public override string compositionString => "";
        public override bool mousePresent => true;
        public override Vector2 mousePosition => position;
        public override Vector2 mouseScrollDelta => Vector2.zero;
        public override bool touchSupported => false;
        public override int touchCount => 0;
        public override float GetAxisRaw(string axisName) => 0;
        public override bool GetButtonDown(string buttonName) => false;
        public override bool GetMouseButton(int button) => button == 0 && held;
        public override bool GetMouseButtonDown(int button) => button == 0 && pressed;
        public override bool GetMouseButtonUp(int button) => button == 0 && released;

        public void Send(StandaloneInputModule module, Vector2 pixel, bool down)
        {
            if (!module || module.inputOverride != this)
                throw new ArgumentException("The input override must belong to the QA module.", nameof(module));
            position = pixel;
            pressed = down && !held;
            released = held && !down;
            held = down;
            try { module.Process(); }
            finally { pressed = released = false; }
        }

        public void Cancel(StandaloneInputModule module) => Send(module, new Vector2(-1, -1), false);
    }
}
