using Towerfall.Gameplay;
using Towerfall.Multiplayer;
using Towerfall.Player;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Scratch test of the multiplayer preparation (no networking): two players in one scene.
/// In Play Mode the scene's player gets PlayerIdentity + LocalPlayerControl + PlayerStateSampler (team Red, local)
/// and a runtime copy of it becomes the second player (team Blue, remote), so the scene file only holds this object.
/// Tab: the keyboard / mouse / camera move to the other player (exactly one local player at a time; the other one
/// is "remote": no input, no camera, no audio listener).
/// </summary>
[DefaultExecutionOrder(-1000)]
public sealed class LocalTwoPlayerTest : MonoBehaviour
{
    [SerializeField] Vector3 secondPlayerOffset = new Vector3(3f, 0f, 0f);
    [SerializeField] bool showHud = true;

    public PlayerIdentity PlayerA { get; private set; }
    public PlayerIdentity PlayerB { get; private set; }

    void Awake()
    {
        var original = FindFirstObjectByType<PrototypePlayerController>();
        if (original == null) { Debug.LogError("[Towerfall] LocalTwoPlayerTest: no player in the scene.", this); enabled = false; return; }
        PlayerA = Prepare(original.gameObject, "Jugador A (rojo)", Team.Red);

        var copy = Instantiate(original.gameObject, original.transform.position + original.transform.rotation * secondPlayerOffset, original.transform.rotation);
        copy.name = original.name + " B";
        PlayerB = copy.GetComponent<PlayerIdentity>();
        PlayerB.SetDisplayName("Jugador B (azul)");
        PlayerB.Team = Team.Blue;
        PlayerB.SetControl(PlayerControl.Remote);            // before its first Start: it never reads the keyboard
        PlayerA.SetControl(PlayerControl.Local);
    }

    static PlayerIdentity Prepare(GameObject player, string label, Team team)
    {
        var id = player.GetComponent<PlayerIdentity>();      // explicit checks: Unity's fake null breaks '??'
        if (id == null) id = player.AddComponent<PlayerIdentity>();
        if (player.GetComponent<LocalPlayerControl>() == null) player.AddComponent<LocalPlayerControl>();
        if (player.GetComponent<PlayerStateSampler>() == null) player.AddComponent<PlayerStateSampler>();
        id.SetDisplayName(label);
        id.Team = team;
        return id;
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb != null && kb.tabKey.wasPressedThisFrame) SwitchLocal();
    }

    /// <summary>Gives this machine's input and camera to the other player.</summary>
    public void SwitchLocal()
    {
        if (PlayerA == null || PlayerB == null) return;
        bool aLocal = PlayerA.IsLocal;
        // remote first, then local: never two local players in the same frame
        (aLocal ? PlayerA : PlayerB).SetControl(PlayerControl.Remote);
        (aLocal ? PlayerB : PlayerA).SetControl(PlayerControl.Local);
    }

    void OnGUI()
    {
        if (!showHud || PlayerA == null || PlayerB == null) return;
        GUI.Label(new Rect(10, 10, 640, 22), "Prueba local 2 jugadores (sin red) - Tab: cambiar de jugador");
        int y = 32;
        foreach (var p in new[] { PlayerA, PlayerB })
        {
            GUI.Label(new Rect(10, y, 640, 22), $"{p.DisplayName}  id {p.PlayerId}  equipo {p.Team}  {(p.IsLocal ? "LOCAL" : "remoto")}  estado {p.Presence}");
            y += 20;
        }
    }
}
