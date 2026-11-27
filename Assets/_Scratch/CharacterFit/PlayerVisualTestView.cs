using Towerfall.Player.Visual;
using UnityEngine;
using UnityEngine.InputSystem;

// TEST ONLY (CharacterFit_PlayerTest). Spectator camera and on-screen readout to watch the visual character while
// the temporary player is driven with the normal controls (WASD, Shift sprint, Space jump, mouse look, click to fire).
// It is NOT the future first/third person camera switch: the player's own camera is left untouched and keeps
// aiming the bazooka; this camera only draws on top of it.
// Keys: F1 behind, F2 right side, F3 front, F4 player's own camera (spectator off), F5 readout on/off.
public class PlayerVisualTestView : MonoBehaviour
{
    public Transform target;                 // temporary player root
    public PlayerVisualDriver driver;
    public BazookaHoldPose pose;
    public int view = 0;
    public bool showReadout = true;
    public float distance = 3.2f, height = 1.3f;

    Camera cam;
    static readonly string[] ViewNames = { "Detrás", "Lateral derecho", "Frontal", "Cámara del jugador" };

    void Awake()
    {
        cam = GetComponent<Camera>();
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.f1Key.wasPressedThisFrame) view = 0;
            if (kb.f2Key.wasPressedThisFrame) view = 1;
            if (kb.f3Key.wasPressedThisFrame) view = 2;
            if (kb.f4Key.wasPressedThisFrame) view = 3;
            if (kb.f5Key.wasPressedThisFrame) showReadout = !showReadout;
        }
        if (cam != null) cam.enabled = view != 3;
    }

    void LateUpdate()
    {
        if (target == null || view == 3) return;
        var yaw = Quaternion.Euler(0f, target.eulerAngles.y + new[] { 0f, -90f, 180f }[view], 0f);
        var focus = target.position + Vector3.up * height;
        transform.position = focus - yaw * Vector3.forward * distance + Vector3.up * 0.25f;
        transform.LookAt(focus);
    }

    void OnGUI()
    {
        if (!showReadout || driver == null) return;
        var s = driver.Current; var a = driver.Animator;
        string st0 = "-", st1 = "-";
        if (a != null && a.isActiveAndEnabled && a.runtimeAnimatorController != null)
        {
            st0 = StateName(a, 0); if (a.layerCount > 1) st1 = StateName(a, 1);
        }
        var r = pose != null ? pose.RightResult : default; var l = pose != null ? pose.LeftResult : default;
        string txt = $"Vista: {ViewNames[view]}  (F1-F4, F5 texto)\n" +
                     $"Velocidad {s.horizontalSpeed:0.00} m/s  Moving {s.moving}  Grounded {s.grounded}  Estado {s.lifeState}\n" +
                     $"Multiplicador carrera {s.runMultiplier:0.00}  Aiming {s.aiming}  AimPitch {s.aimPitch:0}°\n" +
                     $"Capa base: {st0}   Capa disparo: {st1}\n" +
                     $"Disparos detectados {driver.ShotsDetected}  cooldown {s.cooldownLeft:0.00}\n" +
                     (pose != null ? $"IK D alcance {r.reach * 100:0}%{(r.unreachable ? " FUERA DE ALCANCE" : "")}  I {l.reach * 100:0}%{(l.unreachable ? " FUERA DE ALCANCE" : "")}\n" +
                                     $"Mano D->agarre {(pose.RightPalmPoint - pose.RightTarget).magnitude * 100:0.0} cm  Mano I->tubo {(pose.LeftPalmPoint - pose.LeftTarget).magnitude * 100:0.0} cm" : "");
        GUI.Box(new Rect(10, 10, 470, 128), GUIContent.none);
        GUI.Label(new Rect(18, 14, 460, 124), txt);
    }

    static string StateName(Animator a, int layer)
    {
        var info = a.IsInTransition(layer) ? a.GetNextAnimatorStateInfo(layer) : a.GetCurrentAnimatorStateInfo(layer);
        foreach (var n in new[] { "Idle", "Aim", "Run", "Fire", "Empty" }) if (info.IsName(n)) return (a.IsInTransition(layer) ? "→ " : "") + n;
        return "?";
    }
}
