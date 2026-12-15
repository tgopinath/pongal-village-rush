using UnityEngine;
using UnityEngine.InputSystem;

namespace PongalRush.Characters
{
    /// <summary>
    /// Local input: on-screen joystick (steer) + BOOST + HOP on phones; WASD/arrows + Shift/J (boost) + Space (hop) in the
    /// editor; gamepad. The stick is camera-relative, and the chase camera sits behind your cart, so up = straight on.
    /// <see cref="Poll"/> runs every frame and latches presses; <see cref="Consume"/> builds one network input per tick.
    /// </summary>
    public static class PlayerInputSource
    {
        public static Vector2 TouchMove;   // written by UI.VirtualJoystick
        public static bool TouchJump;      // BOOST: latched by the UI button
        public static bool TouchPunch;     // HOP: held while the UI button is down

        static bool _boost, _hop;
        static Vector2 _move;

        public static void Poll()
        {
            Vector2 move = TouchMove;
            bool boost = TouchJump, hop = TouchPunch;
            TouchJump = false;

            var kb = Keyboard.current;
            if (kb != null)
            {
                Vector2 k = Vector2.zero;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) k.y += 1;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) k.y -= 1;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) k.x += 1;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) k.x -= 1;
                if (k != Vector2.zero) move = k;
                boost |= kb.leftShiftKey.wasPressedThisFrame || kb.jKey.wasPressedThisFrame;
                hop |= kb.spaceKey.isPressed;
            }
            var pad = Gamepad.current;
            if (pad != null)
            {
                if (pad.leftStick.ReadValue().sqrMagnitude > 0.04f) move = pad.leftStick.ReadValue();
                boost |= pad.buttonWest.wasPressedThisFrame || pad.rightTrigger.wasPressedThisFrame;
                hop |= pad.buttonSouth.isPressed;
            }
            _move = move;
            _boost |= boost; _hop = hop;
        }

        public static KKInput Consume()
        {
            Poll();
            Vector2 move = _move;
            var cam = Camera.main != null ? Camera.main.transform : null;
            if (cam != null && move != Vector2.zero)
            {
                Vector3 f = cam.forward; f.y = 0; f.Normalize();
                Vector3 r = cam.right; r.y = 0; r.Normalize();
                Vector3 w = f * move.y + r * move.x;
                move = new Vector2(w.x, w.z);
            }
            var input = new KKInput { Move = move };
            input.Buttons.Set(KKInput.Boost, _boost);
            input.Buttons.Set(KKInput.Hop, _hop);
            _boost = false;
            return input;
        }

        public static void Clear() { TouchMove = Vector2.zero; TouchJump = TouchPunch = false; _boost = _hop = false; _move = Vector2.zero; }
    }
}
