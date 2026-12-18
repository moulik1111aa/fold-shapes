using UnityEngine;
#if FOLD_INPUTSYS
using UnityEngine.InputSystem;
#endif

namespace FoldShapes
{
    public enum Act { None, Up, Down, Left, Right, Fold, TurnLeft, TurnRight, Undo, Restart, Menu, Confirm, Pad }

    /// <summary>Keyboard and touch through whichever input system the project has turned on.</summary>
    public static class FoldInput
    {
        public static Act ReadKey()
        {
#if FOLD_INPUTSYS
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame) return Act.Up;
                if (kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame) return Act.Down;
                if (kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame) return Act.Left;
                if (kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame) return Act.Right;
                if (kb.fKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame) return Act.Fold;
                if (kb.qKey.wasPressedThisFrame) return Act.TurnLeft;
                if (kb.eKey.wasPressedThisFrame) return Act.TurnRight;
                if (kb.zKey.wasPressedThisFrame || kb.backspaceKey.wasPressedThisFrame || kb.uKey.wasPressedThisFrame) return Act.Undo;
                if (kb.rKey.wasPressedThisFrame) return Act.Restart;
                if (kb.escapeKey.wasPressedThisFrame || kb.mKey.wasPressedThisFrame) return Act.Menu;
                if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) return Act.Confirm;
                if (kb.pKey.wasPressedThisFrame) return Act.Pad;
                return Act.None;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W)) return Act.Up;
            if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S)) return Act.Down;
            if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A)) return Act.Left;
            if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D)) return Act.Right;
            if (Input.GetKeyDown(KeyCode.F) || Input.GetKeyDown(KeyCode.Space)) return Act.Fold;
            if (Input.GetKeyDown(KeyCode.Q)) return Act.TurnLeft;
            if (Input.GetKeyDown(KeyCode.E)) return Act.TurnRight;
            if (Input.GetKeyDown(KeyCode.Z) || Input.GetKeyDown(KeyCode.Backspace) || Input.GetKeyDown(KeyCode.U)) return Act.Undo;
            if (Input.GetKeyDown(KeyCode.R)) return Act.Restart;
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.M)) return Act.Menu;
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) return Act.Confirm;
            if (Input.GetKeyDown(KeyCode.P)) return Act.Pad;
#endif
            return Act.None;
        }

        /// <summary>True on the frame a finger or the mouse goes down. pos uses GUI coordinates (top-left origin).</summary>
        public static bool PointerDown(out Vector2 pos)
        {
            pos = Vector2.zero;
#if FOLD_INPUTSYS
            var ts = Touchscreen.current;
            if (ts != null)
            {
                foreach (var t in ts.touches)
                {
                    if (t.press.wasPressedThisFrame)
                    {
                        var p = t.position.ReadValue();
                        pos = new Vector2(p.x, Screen.height - p.y);
                        return true;
                    }
                }
            }
            var mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame)
            {
                var p = mouse.position.ReadValue();
                pos = new Vector2(p.x, Screen.height - p.y);
                return true;
            }
            if (ts != null || mouse != null) return false;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            for (int i = 0; i < Input.touchCount; i++)
            {
                var t = Input.GetTouch(i);
                if (t.phase == UnityEngine.TouchPhase.Began)
                {
                    pos = new Vector2(t.position.x, Screen.height - t.position.y);
                    return true;
                }
            }
            if (Input.touchCount == 0 && Input.GetMouseButtonDown(0))
            {
                var p = Input.mousePosition;
                pos = new Vector2(p.x, Screen.height - p.y);
                return true;
            }
#endif
            return false;
        }

        /// <summary>True on the frame a finger or the mouse button comes up. pos uses GUI coordinates (top-left origin).</summary>
        public static bool PointerUp(out Vector2 pos)
        {
            pos = Vector2.zero;
#if FOLD_INPUTSYS
            var ts = Touchscreen.current;
            if (ts != null)
            {
                foreach (var t in ts.touches)
                {
                    if (t.press.wasReleasedThisFrame)
                    {
                        var p = t.position.ReadValue();
                        pos = new Vector2(p.x, Screen.height - p.y);
                        return true;
                    }
                }
            }
            var mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasReleasedThisFrame)
            {
                var p = mouse.position.ReadValue();
                pos = new Vector2(p.x, Screen.height - p.y);
                return true;
            }
            if (ts != null || mouse != null) return false;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            for (int i = 0; i < Input.touchCount; i++)
            {
                var t = Input.GetTouch(i);
                if (t.phase == UnityEngine.TouchPhase.Ended)
                {
                    pos = new Vector2(t.position.x, Screen.height - t.position.y);
                    return true;
                }
            }
            if (Input.touchCount == 0 && Input.GetMouseButtonUp(0))
            {
                var p = Input.mousePosition;
                pos = new Vector2(p.x, Screen.height - p.y);
                return true;
            }
#endif
            return false;
        }

        /// <summary>True while a finger or the mouse button is down. pos uses GUI coordinates (top-left origin).</summary>
        public static bool PointerHeld(out Vector2 pos)
        {
            pos = Vector2.zero;
#if FOLD_INPUTSYS
            var ts = Touchscreen.current;
            if (ts != null)
            {
                var t = ts.primaryTouch;
                if (t.press.isPressed)
                {
                    var p = t.position.ReadValue();
                    pos = new Vector2(p.x, Screen.height - p.y);
                    return true;
                }
            }
            var mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.isPressed)
            {
                var p = mouse.position.ReadValue();
                pos = new Vector2(p.x, Screen.height - p.y);
                return true;
            }
            if (ts != null || mouse != null) return false;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.touchCount > 0)
            {
                var t = Input.GetTouch(0);
                pos = new Vector2(t.position.x, Screen.height - t.position.y);
                return true;
            }
            if (Input.GetMouseButton(0))
            {
                var p = Input.mousePosition;
                pos = new Vector2(p.x, Screen.height - p.y);
                return true;
            }
#endif
            return false;
        }

        public static bool TouchDevice
        {
            get
            {
                if (Application.isMobilePlatform) return true;
#if FOLD_INPUTSYS
                if (Touchscreen.current != null) return true;
#endif
                return false;
            }
        }
    }
}
