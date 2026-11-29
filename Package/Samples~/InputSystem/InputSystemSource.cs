using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;

namespace LTA.UniversalQA.Samples
{
    public static class InputSystemSource
    {
        public static QaInputFrame Read()
        {
            var frame = new QaInputFrame();
            foreach (var device in InputSystem.devices)
                frame.connected |= device switch
                {
                    Touchscreen => QaInputMethod.Touch,
                    Keyboard or Mouse => QaInputMethod.KeyboardMouse,
                    Gamepad => QaInputMethod.Gamepad,
                    XRController => QaInputMethod.XR,
                    _ => QaInputMethod.None
                };
            if (Touchscreen.current?.primaryTouch.press.wasPressedThisFrame == true) frame.buttons |= QaInputMethod.Touch;
            if (Keyboard.current?.anyKey.wasPressedThisFrame == true) frame.buttons |= QaInputMethod.KeyboardMouse;
            var mouse = Mouse.current;
            if (mouse != null && (frame.buttons & QaInputMethod.Touch) == 0)
            {
                frame.mouseDelta = mouse.delta.ReadValue();
                if (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame || mouse.middleButton.wasPressedThisFrame)
                    frame.buttons |= QaInputMethod.KeyboardMouse;
            }
            foreach (var gamepad in Gamepad.all)
            {
                frame.gamepadStick = Mathf.Max(frame.gamepadStick, Mathf.Max(gamepad.leftStick.ReadValue().magnitude,
                    gamepad.rightStick.ReadValue().magnitude));
                if (gamepad.buttonSouth.wasPressedThisFrame || gamepad.buttonNorth.wasPressedThisFrame ||
                    gamepad.buttonEast.wasPressedThisFrame || gamepad.buttonWest.wasPressedThisFrame ||
                    gamepad.startButton.wasPressedThisFrame || gamepad.selectButton.wasPressedThisFrame ||
                    gamepad.dpad.up.wasPressedThisFrame || gamepad.dpad.down.wasPressedThisFrame ||
                    gamepad.dpad.left.wasPressedThisFrame || gamepad.dpad.right.wasPressedThisFrame)
                    frame.buttons |= QaInputMethod.Gamepad;
            }
            return frame;
        }
    }
}
