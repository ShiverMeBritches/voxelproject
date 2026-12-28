using UnityEngine;
using UnityEngine.InputSystem;

namespace VoxelGame.Gameplay
{
    /// <summary>All keyboard / mouse bindings in one place. Polls devices directly through the Input System package.</summary>
    public static class GameInput
    {
        private static Keyboard K => Keyboard.current;
        private static Mouse M => Mouse.current;

        public static Vector2 Move
        {
            get
            {
                if (K == null) return Vector2.zero;
                float x = (K.dKey.isPressed || K.rightArrowKey.isPressed ? 1f : 0f) - (K.aKey.isPressed || K.leftArrowKey.isPressed ? 1f : 0f);
                float y = (K.wKey.isPressed || K.upArrowKey.isPressed ? 1f : 0f) - (K.sKey.isPressed || K.downArrowKey.isPressed ? 1f : 0f);
                return Vector2.ClampMagnitude(new Vector2(x, y), 1f);
            }
        }

        public static Vector2 LookDelta => M != null ? M.delta.ReadValue() : Vector2.zero;
        public static bool JumpPressed => K != null && K.spaceKey.wasPressedThisFrame;
        public static bool JumpHeld => K != null && K.spaceKey.isPressed;
        public static bool DescendHeld => K != null && (K.leftCtrlKey.isPressed || K.cKey.isPressed);
        public static bool Sprint => K != null && K.leftShiftKey.isPressed;
        public static bool MineHeld => M != null && M.leftButton.isPressed;
        public static bool MinePressed => M != null && M.leftButton.wasPressedThisFrame;
        public static bool UsePressed => (M != null && M.rightButton.wasPressedThisFrame) || (K != null && K.eKey.wasPressedThisFrame);
        public static bool UseHeld => (M != null && M.rightButton.isPressed) || (K != null && K.eKey.isPressed);
        public static bool AnyClick => M != null && (M.leftButton.wasPressedThisFrame || M.rightButton.wasPressedThisFrame);
        public static float Scroll => M != null ? M.scroll.ReadValue().y : 0f;
        public static bool CycleToolCheat => K != null && K.tKey.wasPressedThisFrame;
        public static bool ToggleCursor => K != null && K.escapeKey.wasPressedThisFrame;
        public static bool ToggleHelp => K != null && K.f1Key.wasPressedThisFrame;
        public static bool ToggleLamp => K != null && K.fKey.wasPressedThisFrame;
        public static bool WarpNext => K != null && K.nKey.wasPressedThisFrame;
        public static bool ScanPressed => K != null && K.vKey.wasPressedThisFrame;
        public static bool ReturnToShip => K != null && K.hKey.wasPressedThisFrame;
        public static bool Jettison => K != null && K.jKey.wasPressedThisFrame;
        public static bool DroneToggle => K != null && K.gKey.wasPressedThisFrame;
        public static bool DroneFilterNext => K != null && K.tabKey.wasPressedThisFrame;
        public static bool Confirm => K != null && (K.enterKey.wasPressedThisFrame || K.numpadEnterKey.wasPressedThisFrame);
        public static bool QualityCycle => K != null && K.f2Key.wasPressedThisFrame;

        /// <summary>1-based hotbar slot pressed this frame, or 0.</summary>
        public static int HotbarPressed()
        {
            if (K == null) return 0;
            if (K.digit1Key.wasPressedThisFrame) return 1;
            if (K.digit2Key.wasPressedThisFrame) return 2;
            if (K.digit3Key.wasPressedThisFrame) return 3;
            if (K.digit4Key.wasPressedThisFrame) return 4;
            if (K.digit5Key.wasPressedThisFrame) return 5;
            if (K.digit6Key.wasPressedThisFrame) return 6;
            if (K.digit7Key.wasPressedThisFrame) return 7;
            if (K.digit8Key.wasPressedThisFrame) return 8;
            if (K.digit9Key.wasPressedThisFrame) return 9;
            return 0;
        }
    }
}
