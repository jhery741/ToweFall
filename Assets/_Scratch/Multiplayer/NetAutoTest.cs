using System.IO;
using System.Linq;
using System.Text;
using Towerfall.Multiplayer;
using Towerfall.Netcode;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

/// <summary>
/// Command-line automation for testing the build with several copies on one PC (does nothing without arguments,
/// so a normal player never notices it). Arguments:
///   -tfhost                 create a Relay match at start
///   -tfcodefile PATH        host: write the match code to PATH
///   -tfjoin CODE            join with CODE at start
///   -tfjoinfile PATH        join with the code read from PATH (waits until the file exists)
///   -tfbot                  once the own player exists, move it around (walk in a square)
///   -tfshoot SECONDS        fire the bazooka every SECONDS (same network path as a real shot), alternating
///                           between another player and a block of the structure
///   -tfstartat N            host: start the match when N players are in
///   -tfleave SECONDS        leave the match cleanly and quit after SECONDS
///   -tfstatus SECONDS       write a [TFSTAT] status line to the log every SECONDS (default 3)
///   -tfmaxtime SECONDS      safety: quit after SECONDS (default 900)
/// </summary>
[DefaultExecutionOrder(1000)]
public sealed class NetAutoTest : MonoBehaviour
{
    string codeFile, joinCode, joinFile;
    bool host, bot, joined, wroteCode, active;
    float shootEvery = -1, nextShot; int shotCount; System.Random rnd;
    Keyboard botKeyboard; bool statusDue;
    int startAt = -1;
    float leaveAt = -1, statusEvery = 3f, maxTime = 900f, nextStatus, botPhase;
    NetSessionService service;

    static string Arg(string[] a, string name) { int i = System.Array.IndexOf(a, name); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }

    void Awake()
    {
        var a = System.Environment.GetCommandLineArgs();
        host = a.Contains("-tfhost"); bot = a.Contains("-tfbot");
        codeFile = Arg(a, "-tfcodefile"); joinCode = Arg(a, "-tfjoin"); joinFile = Arg(a, "-tfjoinfile");
        if (int.TryParse(Arg(a, "-tfstartat"), out int n)) startAt = n;
        if (float.TryParse(Arg(a, "-tfleave"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float l)) leaveAt = l;
        if (float.TryParse(Arg(a, "-tfstatus"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float s)) statusEvery = s;
        if (float.TryParse(Arg(a, "-tfmaxtime"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float m)) maxTime = m;
        if (float.TryParse(Arg(a, "-tfshoot"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float sh)) shootEvery = sh;
        active = host || bot || joinCode != null || joinFile != null || leaveAt > 0;
        service = FindFirstObjectByType<NetSessionService>();
        if (active) Debug.Log($"[TFSTAT] autotest host={host} join={joinCode ?? joinFile} bot={bot} startAt={startAt} leave={leaveAt} batch={Application.isBatchMode}");
    }

    void Start()
    {
        if (!active || service == null) return;
        if (host) _ = service.HostWithCode();
        else if (joinCode != null) { joined = true; _ = service.JoinWithCode(joinCode); }
    }

    void Update()
    {
        if (!active || service == null) return;
        float t = Time.realtimeSinceStartup;
        var nm = NetworkManager.Singleton;

        if (!joined && joinFile != null && File.Exists(joinFile))
        {
            string c = File.ReadAllText(joinFile).Trim();
            if (c.Length > 0) { joined = true; _ = service.JoinWithCode(c); }
        }
        if (host && !wroteCode && codeFile != null && service.Code.Length > 0) { File.WriteAllText(codeFile, service.Code); wroteCode = true; }
        if (host && startAt > 0 && nm != null && nm.IsServer && nm.ConnectedClientsIds.Count >= startAt && NetMatchState.Instance != null && !NetMatchState.Instance.IsStarted)
            NetMatchState.Instance.StartMatch();

        if (bot) MoveBot();
        if (shootEvery > 0 && t >= nextShot) { nextShot = t + shootEvery; Shoot(); }

        if (t >= nextStatus) { nextStatus = t + statusEvery; statusDue = true; }

        if (leaveAt > 0 && t >= leaveAt) { leaveAt = -1; Debug.Log("[TFSTAT] saliendo de la partida (prueba de desconexion limpia)"); _ = LeaveAndQuit(); }
        if (t >= maxTime) { maxTime = float.MaxValue; Debug.Log("[TFSTAT] tiempo maximo alcanzado"); _ = LeaveAndQuit(); }
    }

    // after DestructionAuthority.LateUpdate (order -100): the logged graph state matches the logged batch count
    void LateUpdate() { if (statusDue) { statusDue = false; Debug.Log(StatusLine(Time.realtimeSinceStartup)); } }

    void OnDestroy() { if (botKeyboard != null) InputSystem.RemoveDevice(botKeyboard); }

    async System.Threading.Tasks.Task LeaveAndQuit()
    {
        try { await service.Leave(); } catch (System.Exception e) { Debug.Log("[TFSTAT] leave: " + e.Message); }
        Debug.Log("[TFSTAT] fin");
        Application.Quit();
    }

    // Drives the real controller like a player would: a virtual keyboard (W/D/S/A square, 0.6 s per side,
    // a jump every 3 s), so walking, jumping, falling and the animation all go through the normal code.
    void MoveBot()
    {
        if (PlayerRegistry.Local == null) return;
        if (botKeyboard == null) botKeyboard = InputSystem.AddDevice<Keyboard>("BotKeyboard");
        botPhase += Time.deltaTime;
        int side = (int)(botPhase / 0.6f) % 4;
        Key k = side switch { 0 => Key.W, 1 => Key.D, 2 => Key.S, _ => Key.A };
        bool jump = (botPhase % 3f) < Time.deltaTime * 1.5f;
        botKeyboard.MakeCurrent();
        InputSystem.QueueStateEvent(botKeyboard, jump ? new KeyboardState(k, Key.Space) : new KeyboardState(k));
    }

    void Shoot()
    {
        var me = PlayerRegistry.Local;
        if (me == null) return;
        var combat = me.GetComponent<NetCombat>();
        if (combat == null) return;
        rnd ??= new System.Random(1000 + (int)me.PlayerId);
        Vector3 target;
        var others = PlayerRegistry.Players.Where(p => p != null && p != me && p.isActiveAndEnabled).ToList();
        if (shotCount++ % 2 == 0 && others.Count > 0) target = others[rnd.Next(others.Count)].transform.position + Vector3.up * 0.9f;
        else
        {
            var auth = FindAnyObjectByType<Towerfall.Destruction.DestructionAuthority>();
            var pieces = auth != null && auth.Scan != null ? auth.Scan.Pieces : null;
            if (pieces == null || pieces.Length == 0) return;
            var near = pieces.Where(p => !p.Leaf && !p.Anchor && p.Transform != null && p.Transform.gameObject.activeInHierarchy)
                             .Where(p => { float d = Vector3.Distance(p.Bounds.center, me.transform.position); return d > 6f && d < 35f; }).ToList();
            if (near.Count == 0) return;
            target = near[rnd.Next(near.Count)].Bounds.center;
        }
        combat.BotFireAt(target);
    }

    string StatusLine(float t)
    {
        var nm = NetworkManager.Singleton;
        var sb = new StringBuilder($"[TFSTAT] t={t:0} ");
        if (nm == null || !nm.IsListening) sb.Append("role=none ");
        else sb.Append($"role={(nm.IsHost ? "host" : "client")} clientId={nm.LocalClientId} connected={nm.IsConnectedClient || nm.IsServer} ");
        sb.Append($"code={service.Code} players={NetTestMenu.PlayersInMatch()}/{NetSessionService.MaxPlayers} started={(NetMatchState.Instance != null && NetMatchState.Instance.IsStarted)} authority={GameAuthority.Current} status=\"{service.Status}\"");
        if (!string.IsNullOrEmpty(service.LastError)) sb.Append($" error=\"{service.LastError}\"");
        sb.Append(" |");
        foreach (var p in PlayerRegistry.Players.Where(p => p != null && p.isActiveAndEnabled).OrderBy(p => p.PlayerId))
        {
            var h = p.GetComponent<NetHealth>(); var drv = p.GetComponentInChildren<Towerfall.Player.Visual.PlayerVisualDriver>(); var c = p.GetComponent<NetCombat>(); var st = p.GetComponent<NetPlayerState>();
            sb.Append($" [id {p.PlayerId} {p.Team} {(p.IsLocal ? "LOCAL" : "remoto")} pos {p.transform.position.x:0.0},{p.transform.position.y:0.0},{p.transform.position.z:0.0} yaw {p.transform.eulerAngles.y:0}");
            if (h != null) sb.Append($" hp {h.Health.Value:0} muerto {h.Dead.Value} muertes {h.Deaths.Value} golpes {h.HitsTaken.Value}");
            if (drv != null) sb.Append($" anim mov {drv.Current.moving} vel {drv.Current.horizontalSpeed:0.0} vy {drv.Current.velocity.y:0.0} suelo {drv.Current.grounded} disp {drv.ShotsDetected} animSpeed {(drv.Animator != null ? drv.Animator.GetFloat("Speed") : -1f):0.0}");
            if (st != null && !p.IsLocal) sb.Append($" estados {st.Received}");
            if (c != null) sb.Append($" tiros pedidos {c.ShotsRequested} aceptados {c.ShotsAccepted} rechazados {c.ShotsRejected} (muerto {c.RejectedDead} cadencia {c.RejectedCooldown} distancia {c.RejectedDistance}) visuales {c.VisualShots}");
            sb.Append("]");
        }
        var ds = NetDestructionSync.Instance; var au = FindAnyObjectByType<Towerfall.Destruction.DestructionAuthority>(); var view = FindAnyObjectByType<Towerfall.Destruction.StructureView>();
        if (ds != null) sb.Append($" | destruccion: mapa ok {ds.MapMatches} lotes {ds.BatchesApplied} piezas {ds.NodesApplied} hash {ds.DestroyedHash:X8}");
        if (au != null && au.Graph != null) sb.Append($" intactas {au.Graph.IntactCount} destruidas {au.TotalDestroyed} secciones {au.TotalSections}");
        if (view != null) sb.Append($" secciones activas {view.ActiveSections}");
        var pool = FindAnyObjectByType<Towerfall.Combat.ProjectilePool>(); var ex = FindAnyObjectByType<Towerfall.Combat.ExplosionSystem>();
        if (pool != null) sb.Append($" cohetes activos {pool.Active}");
        if (ex != null) sb.Append($" detonaciones {ex.Detonations}");
        return sb.ToString();
    }
}
