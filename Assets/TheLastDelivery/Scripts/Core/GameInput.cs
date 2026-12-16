using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace TheLastDelivery
{
    /// <summary>
    /// Tüm klavye ve fare girdilerini tek yerden okur.
    /// Hem yeni Input System paketiyle hem de eski Input Manager ile çalışır.
    /// </summary>
    public static class GameInput
    {
#if ENABLE_INPUT_SYSTEM
        static bool Held(Key key)
        {
            var keyboard = Keyboard.current;
            return keyboard != null && keyboard[key].isPressed;
        }

        static bool Pressed(Key key)
        {
            var keyboard = Keyboard.current;
            return keyboard != null && keyboard[key].wasPressedThisFrame;
        }
#endif

        /// <summary>WASD: x = sağ/sol, y = ileri/geri.</summary>
        public static Vector2 Move()
        {
#if ENABLE_INPUT_SYSTEM
            float x = (Held(Key.D) ? 1f : 0f) - (Held(Key.A) ? 1f : 0f);
            float y = (Held(Key.W) ? 1f : 0f) - (Held(Key.S) ? 1f : 0f);
            return Vector2.ClampMagnitude(new Vector2(x, y), 1f);
#else
            return Vector2.ClampMagnitude(new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical")), 1f);
#endif
        }

        /// <summary>Fare hareketi, eski "Mouse X/Y" eksenleriyle aynı ölçekte.</summary>
        public static Vector2 Look()
        {
#if ENABLE_INPUT_SYSTEM
            var mouse = Mouse.current;
            return mouse == null ? Vector2.zero : mouse.delta.ReadValue() * 0.1f;
#else
            return new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y"));
#endif
        }

        public static bool SprintHeld()
        {
#if ENABLE_INPUT_SYSTEM
            return Held(Key.LeftShift);
#else
            return Input.GetKey(KeyCode.LeftShift);
#endif
        }

        public static bool CrouchHeld()
        {
#if ENABLE_INPUT_SYSTEM
            return Held(Key.LeftCtrl) || Held(Key.C);
#else
            return Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.C);
#endif
        }

        public static bool InteractPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Pressed(Key.E);
#else
            return Input.GetKeyDown(KeyCode.E);
#endif
        }

        /// <summary>Test: F2 = sıradaki görevi atla.</summary>
        public static bool DebugSkipPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Pressed(Key.F2);
#else
            return Input.GetKeyDown(KeyCode.F2);
#endif
        }

        /// <summary>Test: F3 = sonraki geceye geç.</summary>
        public static bool DebugNextNightPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Pressed(Key.F3);
#else
            return Input.GetKeyDown(KeyCode.F3);
#endif
        }

        /// <summary>R: kapıyı kilitle / kilidi aç.</summary>
        public static bool LockPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Pressed(Key.R);
#else
            return Input.GetKeyDown(KeyCode.R);
#endif
        }

        public static bool FlashlightPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Pressed(Key.F);
#else
            return Input.GetKeyDown(KeyCode.F);
#endif
        }

        public static bool PausePressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Pressed(Key.Escape);
#else
            return Input.GetKeyDown(KeyCode.Escape);
#endif
        }

        public static bool ClickPressed()
        {
#if ENABLE_INPUT_SYSTEM
            var mouse = Mouse.current;
            return mouse != null && mouse.leftButton.wasPressedThisFrame;
#else
            return Input.GetMouseButtonDown(0);
#endif
        }

        public static bool RightClickPressed()
        {
#if ENABLE_INPUT_SYSTEM
            var mouse = Mouse.current;
            return mouse != null && mouse.rightButton.wasPressedThisFrame;
#else
            return Input.GetMouseButtonDown(1);
#endif
        }

        static float ScrollY()
        {
#if ENABLE_INPUT_SYSTEM
            var mouse = Mouse.current;
            return mouse == null ? 0f : mouse.scroll.ReadValue().y;
#else
            return Input.mouseScrollDelta.y;
#endif
        }

        // ---------- Telefon ve menüler ----------

        /// <summary>Tab: telefonu aç / kapat.</summary>
        public static bool PhonePressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Pressed(Key.Tab);
#else
            return Input.GetKeyDown(KeyCode.Tab);
#endif
        }

        public static bool UpPressed()
        {
#if ENABLE_INPUT_SYSTEM
            bool key = Pressed(Key.W) || Pressed(Key.UpArrow);
#else
            bool key = Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.UpArrow);
#endif
            return key || ScrollY() > 0.01f;
        }

        public static bool DownPressed()
        {
#if ENABLE_INPUT_SYSTEM
            bool key = Pressed(Key.S) || Pressed(Key.DownArrow);
#else
            bool key = Input.GetKeyDown(KeyCode.S) || Input.GetKeyDown(KeyCode.DownArrow);
#endif
            return key || ScrollY() < -0.01f;
        }

        public static bool LeftPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Pressed(Key.A) || Pressed(Key.LeftArrow);
#else
            return Input.GetKeyDown(KeyCode.A) || Input.GetKeyDown(KeyCode.LeftArrow);
#endif
        }

        public static bool RightPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Pressed(Key.D) || Pressed(Key.RightArrow);
#else
            return Input.GetKeyDown(KeyCode.D) || Input.GetKeyDown(KeyCode.RightArrow);
#endif
        }

        /// <summary>Seç: E, Enter veya sol tık.</summary>
        public static bool ConfirmPressed()
        {
#if ENABLE_INPUT_SYSTEM
            bool key = Pressed(Key.E) || Pressed(Key.Enter);
#else
            bool key = Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.Return);
#endif
            return key || ClickPressed();
        }

        /// <summary>Geri: Q, Backspace veya sağ tık.</summary>
        public static bool BackPressed()
        {
#if ENABLE_INPUT_SYSTEM
            bool key = Pressed(Key.Q) || Pressed(Key.Backspace);
#else
            bool key = Input.GetKeyDown(KeyCode.Q) || Input.GetKeyDown(KeyCode.Backspace);
#endif
            return key || RightClickPressed();
        }
    
        /// <summary>Diyalog seçimi: 1, 2, 3 (üst sıra veya sayı tuşları). Basılan seçeneğin sırası (0'dan), yoksa -1.</summary>
        public static int ChoicePressed()
        {
#if ENABLE_INPUT_SYSTEM
            if (Pressed(Key.Digit1) || Pressed(Key.Numpad1)) return 0;
            if (Pressed(Key.Digit2) || Pressed(Key.Numpad2)) return 1;
            if (Pressed(Key.Digit3) || Pressed(Key.Numpad3)) return 2;
#else
            if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1)) return 0;
            if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2)) return 1;
            if (Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.Keypad3)) return 2;
#endif
            return -1;
        }
    }

}
