using System.IO;
using System.Linq;
using System.Text;
using Towerfall.Multiplayer;
using Towerfall.Netcode;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Command-line automation for testing the build with several copies on one PC (does nothing without arguments,
/// so a normal player never notices it). Arguments:
///   -tfhost                 create a Relay match at start
///   -tfcodefile PATH        host: write the match code to PATH
///   -tfjoin CODE            join with CODE at start
///   -tfjoinfile PATH        join with the code read from PATH (waits until the file exists)
///   -tfbot                  once the own player exists, move it around (walk in a square)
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

        if (t >= nextStatus) { nextStatus = t + statusEvery; Debug.Log(StatusLine(t)); }

        if (leaveAt > 0 && t >= leaveAt) { leaveAt = -1; Debug.Log("[TFSTAT] saliendo de la partida (prueba de desconexion limpia)"); _ = LeaveAndQuit(); }
        if (t >= maxTime) { maxTime = float.MaxValue; Debug.Log("[TFSTAT] tiempo maximo alcanzado"); _ = LeaveAndQuit(); }
    }

    async System.Threading.Tasks.Task LeaveAndQuit()
    {
        try { await service.Leave(); } catch (System.Exception e) { Debug.Log("[TFSTAT] leave: " + e.Message); }
        Debug.Log("[TFSTAT] fin");
        Application.Quit();
    }

    void MoveBot()
    {
        var me = PlayerRegistry.Local;
        if (me == null) return;
        var cc = me.GetComponent<CharacterController>();
        if (cc == null || !cc.enabled) return;
        botPhase += Time.deltaTime;
        int side = (int)(botPhase / 2f) % 4;                     // walk a 2 s per side square at 2.5 m/s
        Vector3 dir = side switch { 0 => Vector3.forward, 1 => Vector3.right, 2 => Vector3.back, _ => Vector3.left };
        cc.Move(dir * 2.5f * Time.deltaTime);
        me.transform.rotation = Quaternion.LookRotation(dir);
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
            sb.Append($" [id {p.PlayerId} {p.Team} {(p.IsLocal ? "LOCAL" : "remoto")} pos {p.transform.position.x:0.0},{p.transform.position.y:0.0},{p.transform.position.z:0.0} yaw {p.transform.eulerAngles.y:0}]");
        return sb.ToString();
    }
}
