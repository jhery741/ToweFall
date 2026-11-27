using UnityEngine.InputSystem;

namespace Towerfall.Tests.PlayMode
{
    /// <summary>
    /// Keeps the real keyboard, mouse and gamepads out of a Play Mode test: the project-wide "Player"
    /// action map is disabled while the test runs (actions then read zero / not pressed), and put back
    /// as it was afterwards. The player controller keeps running normally (gravity, respawn), it just
    /// receives no input. Call Begin() after the scene is loaded (the controller enables the actions
    /// in its Awake) and End() in TearDown.
    /// </summary>
    public static class TestInputIsolation
    {
        static bool wasEnabled;
        static InputActionMap disabled;

        public static void Begin()
        {
            End();
            var map = InputSystem.actions != null ? InputSystem.actions.FindActionMap("Player", false) : null;
            if (map == null) return;
            wasEnabled = map.enabled;
            map.Disable();
            disabled = map;
        }

        public static void End()
        {
            if (disabled == null) return;
            if (wasEnabled) disabled.Enable();
            disabled = null;
        }
    }
}
