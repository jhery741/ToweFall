using Towerfall.Combat;
using Towerfall.Destruction;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Towerfall.Diagnostics
{
    /// <summary>
    /// On-screen stats for the destruction prototype. F1 toggles the panel, F5 reloads the
    /// scene (restores the intact map), Esc releases the mouse.
    /// </summary>
    public sealed class DestructionDebugHUD : MonoBehaviour
    {
        [SerializeField] DestructionAuthority authority;
        [SerializeField] StructureView view;
        [SerializeField] DebrisPool debris;
        [SerializeField] ProjectilePool projectiles;

        bool showPanel = true;
        float fps;
        GUIStyle style;

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (dt > 0f) fps = fps <= 0f ? 1f / dt : Mathf.Lerp(fps, 1f / dt, 0.05f);

            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.f1Key.wasPressedThisFrame) showPanel = !showPanel;
            if (kb.f5Key.wasPressedThisFrame) ReloadScene();
        }

        void OnGUI()
        {
            style ??= new GUIStyle(GUI.skin.label) { fontSize = 14, richText = true };

            // Crosshair
            float cx = Screen.width * 0.5f, cy = Screen.height * 0.5f;
            GUI.Label(new Rect(cx - 6, cy - 12, 20, 24), "<b>+</b>", style);

            if (!showPanel) return;
            var g = authority != null ? authority.Graph : null;
            string text =
                $"<b>Towerfall - prototipo de destrucción</b>\n" +
                $"FPS: {fps:0}\n" +
                (g != null
                    ? $"Piezas intactas: {g.IntactCount} / {g.NodeCount}\n" +
                      $"Anclajes rojo/azul: {g.CountIntactAnchors(StructureRegion.RedIsland)} / {g.CountIntactAnchors(StructureRegion.BlueIsland)}\n" +
                      $"Grafo construido en: {authority.Scan.BuildMilliseconds:0.0} ms\n" +
                      $"Última explosión: {authority.LastExplosionHits} piezas alcanzadas\n" +
                      $"Última integridad: {authority.LastResolveMs:0.00} ms (máx {authority.MaxResolveMs:0.00}), {authority.LastNodesVisited} nodos visitados\n" +
                      $"Destruidas: {authority.TotalDestroyed}  Secciones: {authority.TotalSections}\n"
                    : "Sin grafo estructural\n") +
                (view != null ? $"Secciones cayendo: {view.ActiveSections}\n" : "") +
                (debris != null ? $"Escombros activos: {debris.ActiveCount} / {debris.Capacity}\n" : "") +
                (projectiles != null ? $"Cohetes en vuelo: {projectiles.Active}\n" : "") +
                "\nClic: disparar | WASD | Espacio: saltar | Shift: correr\nF1: panel | F5: recargar mapa | Esc: liberar ratón";

            GUI.Box(new Rect(10, 10, 430, 250), GUIContent.none);
            GUI.Label(new Rect(20, 16, 420, 240), text, style);
        }

        static void ReloadScene()
        {
            var scene = SceneManager.GetActiveScene();
#if UNITY_EDITOR
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(
                scene.path, new LoadSceneParameters(LoadSceneMode.Single));
#else
            if (scene.buildIndex >= 0) SceneManager.LoadScene(scene.buildIndex);
#endif
        }
    }
}
