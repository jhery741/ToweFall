using Towerfall.Multiplayer;
using Towerfall.Netcode;
using Unity.Netcode;
using UnityEngine;

namespace Towerfall.NetGame
{
    /// <summary>
    /// Cannon prompts and panel (2026-12-12), in the scaled HUD space of NetMatchHud (added next to it). Near a cannon:
    /// "[T] Entrar en el canon" for an own one, "Canon enemigo" / "Canon inutilizado" otherwise. Inside: elevation, power
    /// (and speed), estimated range, reload and the controls; the trajectory itself is drawn in the world by
    /// NetCannonUser. The host's refusals are shown for a moment.
    /// </summary>
    public sealed class CannonHud : MonoBehaviour
    {
        GUIStyle big, small;
        static float S => NetMatchHud.UiScale;
        static float W => Screen.width / S;
        static float H => Screen.height / S;

        public static Rect PanelRect(float w, float h) => new(w / 2f - 380f, h - 236f, 760f, 110f);
        public static Rect PromptRect(float w, float h) => new(w / 2f - 230f, h * 0.62f, 460f, 40f);

        static bool Active => NetGameFlow.Instance != null && NetGameFlow.Instance.InGame && NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;

        void Styles()
        {
            if (big != null) return;
            big = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold, richText = true, alignment = TextAnchor.MiddleCenter, wordWrap = false, clipping = TextClipping.Clip };
            big.normal.textColor = new Color(1f, 0.96f, 0.88f);
            small = new GUIStyle(big) { fontSize = 15 };
        }

        static void Box(Rect r, float a) { GUI.color = new Color(0f, 0f, 0f, a); GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = Color.white; }

        void OnGUI()
        {
            if (!Active) return;
            var me = PlayerRegistry.Local;
            var user = me != null ? me.GetComponent<NetCannonUser>() : null;
            var sys = NetCannonSystem.Instance;
            if (user == null || sys == null || !sys.Ready) return;
            GUI.matrix = Matrix4x4.Scale(new Vector3(S, S, 1f));
            Styles();
            if (user.SeatedIn >= 0)
            {
                var s = sys.State(user.SeatedIn);
                var r = PanelRect(W, H);
                if (ArcadeHud.Showing) r.y -= 60f;                       // 2026-12-12: above the redesigned bottom HUD
                Box(r, 0.6f);
                float reload = Mathf.Max(0f, (float)(s.CooldownEnd - NetworkManager.Singleton.ServerTime.Time));
                float g = me.GetComponent<Towerfall.Player.PrototypePlayerController>() is { } pc ? pc.Gravity : 20f;
                string target = user.PreviewOverVoid ? "<color=#ff6050>al vacio</color>" : user.PreviewLands ? $"<color=#70ff80>aterriza a {Vector3.Distance(sys.FeetOf(user.SeatedIn), user.PreviewEnd):0} m</color>" : "<color=#ffa040>choca con un obstaculo</color>";
                GUI.Label(new Rect(r.x, r.y + 6, r.width, 28), $"CAÑÓN   ·   {target}", big);
                GUI.Label(new Rect(r.x, r.y + 38, r.width, 24),
                    $"Elevación {user.AimElevation:0}°   ·   Potencia {user.Power * 100f:0} % ({CannonRules.Speed(user.Power):0} m/s)   ·   Alcance en llano ~{CannonRules.FlatRange(user.AimElevation, user.Power, g):0} m"
                    + (reload > 0f ? $"   ·   <color=#ffb060>recargando {reload:0.0} s</color>" : ""), small);
                GUI.Label(new Rect(r.x, r.y + 70, r.width, 24), "Ratón apuntar  ·  Rueda o W/S potencia  ·  Clic dispararse  ·  T o Espacio salir", small);
            }
            else
            {
                string text = user.NearIndex >= 0 ? $"<color=#ffd34a>[T]</color> Entrar en el cañón ({CannonRules.Spots[user.NearIndex].Name})"
                            : user.NearEnemyIndex >= 0 ? "<color=#ff8070>Cañón enemigo</color>: solo lo puede usar su equipo"
                            : user.NearDisabledIndex >= 0 ? "<color=#a0a0a0>Cañón inutilizado</color>: ha perdido su soporte" : null;
                if (text != null) { var r = PromptRect(W, H); Box(r, 0.5f); GUI.Label(r, text, small); }
            }
            if (Time.unscaledTime - user.LastRefusalTime < 2.5f)
            {
                var r = PromptRect(W, H); r.y -= 46f;
                Box(r, 0.5f); GUI.Label(r, $"<color=#ff9a8a>{user.LastRefusal}</color>", small);
            }
        }
    }
}
