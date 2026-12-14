using System;
using System.Collections.Generic;
using Towerfall.Gameplay;
using UnityEngine;

namespace Towerfall.Spawners
{
    public enum RespawnResult : byte
    {
        /// <summary>A platform was chosen; the player can be placed.</summary>
        Spawned = 0,
        /// <summary>No platform usable right now, but the team still has platforms that are not lost.</summary>
        Wait = 1,
        /// <summary>Every platform of the team is lost: the player can never respawn.</summary>
        NoneLeft = 2,
    }

    /// <summary>
    /// Decides where players respawn (local logic today; the same object would run on the server).
    ///
    /// Requests (RequestRespawn) join a FIFO line per team (RespawnQueue). ProcessQueue - the ONLY
    /// place where respawns are granted - serves each line from its head: the head gets the least
    /// recently used platform among the usable ones; nobody behind it is served while the head
    /// cannot be (strict FIFO: no player is overtaken, so nobody waits forever while others respawn).
    /// The queue is processed at once when a request arrives and then every processInterval seconds.
    ///
    /// A platform is usable for a player when it is of the player's team, Available, still valid
    /// when asked (at rest, upright, supported, room above), not reserved by another player, and has
    /// room for the player's whole capsule at the spawn pose (blocks, walls, bridge, platforms, other
    /// players and physical sections all count; the player itself and the receiving platform do not).
    ///
    /// Granting: reserve -> re-check the platform and the room -> place the player -> keep the
    /// reservation while the player stays on the platform. If the re-check fails, the reservation is
    /// dropped and another platform is tried; with none left the player stays at the head of its line.
    /// A reservation is released when the player leaves the platform, cancels / is disabled, requests
    /// a new respawn, when the platform stops being Available or is lost, or after a safety timeout.
    /// </summary>
    public sealed class RespawnService : MonoBehaviour
    {
        [SerializeField] SpawnRegistry registry;
        [Tooltip("Players face this point (horizontally) when they appear: the tower centre.")]
        [SerializeField] Vector3 facePoint;
        [SerializeField] float playerHeight = 1.8f;
        [SerializeField] float playerRadius = 0.4f;
        [Tooltip("Waiting players are served again every this many seconds (and at once when a request arrives).")]
        [SerializeField] float processInterval = 0.25f;
        [Tooltip("Safety net: a reservation never lasts longer than this, whatever happens to its player.")]
        [SerializeField] float maxReservationTime = 20f;

        /// <summary>Gap between the platform's top face and the bottom of the player's capsule at spawn.</summary>
        public const float SpawnClearance = 0.05f;

        /// <summary>Raised once per team when its last non-lost platform is lost.</summary>
        public event Action<Team> TeamOutOfSpawns;

        public SpawnRegistry Registry => registry;
        public int SpawnsGranted { get; private set; }
        public float ProcessInterval => processInterval;
        public float MaxReservationTime { get => maxReservationTime; set => maxReservationTime = value; }

        readonly Dictionary<SpawnPlatform, long> lastUsed = new();
        readonly Dictionary<SpawnPlatform, float> lastUsedAt = new();   // 2026-12-13: first appearances of up to 4 team-mates at once
        readonly List<SpawnCandidate> candidates = new();
        readonly List<SpawnPlatform> candidatePlatforms = new();
        readonly HashSet<SpawnPlatform> rejected = new();
        readonly Collider[] blockers = new Collider[32];
        readonly HashSet<Team> outOfSpawns = new();
        readonly SpawnReservations<SpawnPlatform> reservations = new();
        readonly RespawnQueue queue = new();
        readonly Dictionary<ulong, IRespawnTarget> targets = new();
        readonly List<ulong> scratchIds = new();
        long useCounter;
        int roomMask;
        float nextProcess;
        bool processing, processAgain;

        void Awake()
        {
            // Everything a player could end up inside of. Cosmetic debris cubes are filtered out below.
            roomMask = LayerMask.GetMask("Default", "Environment", "Block", "Debris", "Generator", "Player");
            if (registry == null) registry = GetComponent<SpawnRegistry>();
        }

        void OnEnable()
        {
            if (registry != null) registry.PlatformStateChanged += OnPlatformStateChanged;
        }

        void OnDisable()
        {
            if (registry != null) registry.PlatformStateChanged -= OnPlatformStateChanged;
        }

        void OnPlatformStateChanged(SpawnPlatform platform, SpawnState state)
        {
            // A platform that is no longer Available (pushed, moving, tilted, lost) holds nobody's place.
            if (state != SpawnState.Available) reservations.ReleasePlatform(platform, out _);
            if (state == SpawnState.Lost)
            {
                // Declared only when nothing recoverable is left (never while a platform is merely unavailable).
                if (registry.CountNotLost(platform.Team) == 0 && outOfSpawns.Add(platform.Team))
                {
                    TeamOutOfSpawns?.Invoke(platform.Team);
                    nextProcess = 0f;   // tell the waiting players of that team at the next update
                }
            }
        }

        void Update()
        {
            ReleaseFinishedReservations();
            if (queue.TotalCount > 0 && Time.time >= nextProcess) ProcessQueue();
        }

        // ------------------------------------------------------------------ requests

        /// <summary>
        /// The player asks to respawn. It joins its team's line (keeping its place if already in it) and
        /// the line is processed at once: the player is called back with OnSpawnGranted, OnSpawnWaiting
        /// or OnNoSpawnsLeft before this returns. Any reservation it still held is released first.
        /// </summary>
        public RespawnResult RequestRespawn(IRespawnTarget target)
        {
            if (target == null || target.PlayerId == 0) return RespawnResult.NoneLeft;
            ulong id = target.PlayerId;
            reservations.Release(id);
            targets[id] = target;

            if (registry == null || registry.CountNotLost(target.Team) == 0)
            {
                if (registry != null && !HasAnyPlatformOf(target.Team))
                    Debug.LogError($"[Towerfall] {name}: a {target.Team} player asked a respawn service whose registry has no {target.Team} platform.", this);
                queue.Remove(id);
                targets.Remove(id);
                target.OnNoSpawnsLeft();
                return RespawnResult.NoneLeft;
            }

            bool joined = queue.Enqueue(id, target.Team);
            ProcessQueue();
            if (reservations.TryGetPlatform(id, out _) && !queue.Contains(id)) return RespawnResult.Spawned;
            if (queue.Contains(id))
            {
                if (joined) target.OnSpawnWaiting();
                return RespawnResult.Wait;
            }
            return RespawnResult.NoneLeft;
        }

        /// <summary>The player no longer wants to respawn (cancelled, disabled, destroyed): leaves the line and frees its platform.</summary>
        public void CancelRequest(ulong playerId)
        {
            queue.Remove(playerId);
            reservations.Release(playerId);
            targets.Remove(playerId);
        }

        public void CancelRequest(IRespawnTarget target)
        {
            if (target != null) CancelRequest(target.PlayerId);
        }

        public bool IsQueued(ulong playerId) => queue.Contains(playerId);
        public int QueuePosition(ulong playerId) => queue.PositionOf(playerId);
        public int QueueCount(Team team) => queue.Count(team);
        public bool IsReserved(SpawnPlatform platform) => reservations.IsReserved(platform);
        public bool TryGetReservation(ulong playerId, out SpawnPlatform platform) => reservations.TryGetPlatform(playerId, out platform);
        public bool TryGetReservationHolder(SpawnPlatform platform, out ulong playerId) => reservations.TryGetHolder(platform, out playerId);

        // ---------------------------------------------------------- single coordination point

        /// <summary>Serves every team's line from its head. The only place where respawns are granted.</summary>
        void ProcessQueue()
        {
            if (processing) { processAgain = true; return; }   // a callback asked for a respawn: run again after this pass
            processing = true;
            try
            {
                do
                {
                    processAgain = false;
                    foreach (var team in RespawnQueue.Teams)
                    {
                        while (queue.TryPeek(team, out ulong id))
                        {
                            if (!targets.TryGetValue(id, out var target) || IsGone(target))
                            {
                                CancelRequest(id);
                                continue;
                            }
                            if (registry == null || registry.CountNotLost(team) == 0)
                            {
                                queue.Remove(id);
                                targets.Remove(id);
                                target.OnNoSpawnsLeft();
                                continue;
                            }
                            if (!TryServe(target)) break;        // strict FIFO: nobody overtakes the head
                            queue.Remove(id);
                        }
                    }
                } while (processAgain);
            }
            finally
            {
                processing = false;
                nextProcess = Time.time + processInterval;
            }
        }

        /// <summary>Reserves, re-checks and places. False (and no reservation kept) when no platform can take the player now.</summary>
        bool TryServe(IRespawnTarget target)
        {
            ulong id = target.PlayerId;
            rejected.Clear();
            for (int attempt = 0; attempt <= registry.All.Count; attempt++)
            {
                int pick = ChooseFor(target.Team, id, target);
                if (pick < 0) return false;
                var platform = candidatePlatforms[pick];
                if (!reservations.TryReserve(id, platform, Time.time)) { rejected.Add(platform); continue; }

                // Re-check right before applying the pose: still of the right team, available, valid, with room.
                var feet = SpawnFeet(platform, target.CapsuleCenter, target.CapsuleHeight);
                if (platform.Team != target.Team || platform.State != SpawnState.Available || !platform.IsValidNow() ||
                    !HasRoom(feet, target.Root, target.CapsuleCenter, target.CapsuleHeight, target.CapsuleRadius, platform))
                {
                    reservations.Release(id);
                    rejected.Add(platform);
                    continue;
                }

                lastUsed[platform] = ++useCounter;
                SpawnsGranted++;
                target.OnSpawnGranted(feet, FacingRotation(feet), platform);
                Physics.SyncTransforms();   // the placed player is seen by the room checks of the next requests
                return true;
            }
            return false;
        }

        int ChooseFor(Team team, ulong playerId, IRespawnTarget target)
        {
            candidates.Clear();
            candidatePlatforms.Clear();
            foreach (var p in registry.All)
            {
                bool usable = p.Team == team && p.State == SpawnState.Available && !rejected.Contains(p) &&
                              !reservations.IsReservedByOther(p, playerId) && p.IsValidNow();
                if (usable && target != null)
                    usable = HasRoom(SpawnFeet(p, target.CapsuleCenter, target.CapsuleHeight), target.Root,
                                     target.CapsuleCenter, target.CapsuleHeight, target.CapsuleRadius, p);
                candidates.Add(new SpawnCandidate
                {
                    Team = p.Team,
                    Usable = usable,
                    ReservedByOther = reservations.IsReservedByOther(p, playerId),
                    LastUsed = lastUsed.TryGetValue(p, out long s) ? s : 0L,
                });
                candidatePlatforms.Add(p);
            }
            return SpawnSelection.Choose(candidates, team);
        }

        void ReleaseFinishedReservations()
        {
            if (reservations.Count == 0) return;
            reservations.CopyPlayers(scratchIds);
            foreach (ulong id in scratchIds)
            {
                if (!reservations.TryGetPlatform(id, out var platform)) continue;
                bool gone = !targets.TryGetValue(id, out var target) || IsGone(target);
                if (gone || platform == null || !platform.isActiveAndEnabled || !IsOnPlatform(target.Root.position, platform, target.CapsuleRadius))
                {
                    reservations.Release(id);
                    if (gone) targets.Remove(id);
                }
            }
            scratchIds.Clear();
            reservations.ExpireOlderThan(Time.time, maxReservationTime, scratchIds);
            scratchIds.Clear();
        }

        static bool IsGone(IRespawnTarget t) => t is UnityEngine.Object o && o == null;

        bool HasAnyPlatformOf(Team team)
        {
            foreach (var p in registry.All) if (p.Team == team) return true;
            return false;
        }

        // ------------------------------------------------------------ compatibility API

        /// <summary>
        /// Immediate pick for a single caller, without queue or reservation (original single-player API).
        /// Platforms reserved by queued players are never offered.
        /// </summary>
        public RespawnResult TryGetSpawn(Team team, GameObject player, out Vector3 position, out Quaternion rotation,
                                         out SpawnPlatform platform, bool requireSettled = true)
        {
            position = default;
            rotation = Quaternion.identity;
            platform = null;
            if (registry == null || registry.CountNotLost(team) == 0) return RespawnResult.NoneLeft;

            rejected.Clear();
            candidates.Clear();
            candidatePlatforms.Clear();
            foreach (var p in registry.All)
            {
                // requireSettled false (2026-12-13, first appearance at the start of a match): a platform still in its short
                // settle time after the map loaded counts too, if it is valid right now (never a lost one)
                bool ready = p.State == SpawnState.Available || (!requireSettled && p.State != SpawnState.Lost);
                // a platform given in the last 3 s is not offered again (several players of a team appearing together)
                bool fresh = !lastUsedAt.TryGetValue(p, out float at) || Time.time - at > 3f;
                bool usable = p.Team == team && ready && fresh && !reservations.IsReserved(p) &&
                              p.IsValidNow() && HasRoomForPlayer(StandPoint(p), player, p);
                candidates.Add(new SpawnCandidate { Team = p.Team, Usable = usable, LastUsed = lastUsed.TryGetValue(p, out long s) ? s : 0L });
                candidatePlatforms.Add(p);
            }
            int pick = SpawnSelection.Choose(candidates, team);
            if (pick < 0) return RespawnResult.Wait;

            platform = candidatePlatforms[pick];
            lastUsed[platform] = ++useCounter; lastUsedAt[platform] = Time.time;
            SpawnsGranted++;
            position = StandPoint(platform);
            rotation = FacingRotation(position);
            return RespawnResult.Spawned;
        }

        // --------------------------------------------------------------------- geometry

        /// <summary>Feet position of a standard player (capsule bottom at its feet) on the centre of the platform's top face.</summary>
        public static Vector3 StandPoint(SpawnPlatform p) => p.SpawnPoint + Vector3.up * SpawnClearance;

        /// <summary>
        /// Feet position for a capsule (local centre / height) so that its bottom is SpawnClearance above
        /// the centre of the platform's top face: on it, never inside it.
        /// </summary>
        public static Vector3 SpawnFeet(SpawnPlatform p, Vector3 capsuleCenter, float capsuleHeight)
        {
            float bottom = capsuleCenter.y - capsuleHeight * 0.5f;   // capsule bottom relative to the feet
            return p.SpawnPoint + Vector3.up * (SpawnClearance - bottom);
        }

        Quaternion FacingRotation(Vector3 position)
        {
            Vector3 look = facePoint - position;
            look.y = 0f;
            return look.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(look.normalized, Vector3.up) : Quaternion.identity;
        }

        /// <summary>
        /// Whether the player still stands on (or jumps just above) the platform: feet over the top face
        /// (widened by the capsule radius), from slightly below it to a jump's height above.
        /// </summary>
        public static bool IsOnPlatform(Vector3 feet, SpawnPlatform p, float radius)
        {
            var local = p.transform.InverseTransformPoint(feet);
            var h = p.Size * 0.5f;
            return Mathf.Abs(local.x) <= h.x + radius && Mathf.Abs(local.z) <= h.z + radius &&
                   local.y >= h.y - 0.3f && local.y <= h.y + 2.5f;
        }

        /// <summary>
        /// Room for a capsule standing upright with its feet at <paramref name="feet"/>: nothing but the
        /// player itself, the receiving platform and cosmetic debris may overlap it.
        /// </summary>
        public bool HasRoom(Vector3 feet, Transform playerRoot, Vector3 center, float height, float radius, SpawnPlatform platform)
        {
            var c = feet + center;
            float half = Mathf.Max(height * 0.5f - radius, 0f);
            int n = Physics.OverlapCapsuleNonAlloc(c - Vector3.up * half, c + Vector3.up * half, radius, blockers, roomMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var col = blockers[i];
                if (playerRoot != null && col.transform.IsChildOf(playerRoot)) continue;
                if (platform != null && col.attachedRigidbody != null && col.attachedRigidbody == platform.Body) continue;
                if (!SpawnPlatform.BlocksPlayerSpace(col)) continue;          // cosmetic debris cubes
                return false;
            }
            return true;
        }

        /// <summary>Room check with the player's CharacterController capsule (or the default 1.8 x 0.4 one).</summary>
        public bool HasRoomForPlayer(Vector3 feet, GameObject player, SpawnPlatform platform)
        {
            var cc = player != null ? player.GetComponent<CharacterController>() : null;
            if (cc != null) return HasRoom(feet, player.transform, cc.center, cc.height, cc.radius + cc.skinWidth, platform);
            return HasRoom(feet, player != null ? player.transform : null, Vector3.up * (playerHeight * 0.5f), playerHeight, playerRadius, platform);
        }
    }

    /// <summary>What the selection rule needs to know about one platform.</summary>
    public struct SpawnCandidate
    {
        public Team Team;
        /// <summary>Available, valid now, with room for the player.</summary>
        public bool Usable;
        public bool ReservedByOther;
        /// <summary>Use stamp of its last respawn (0 = never used).</summary>
        public long LastUsed;
    }

    /// <summary>Pure, deterministic selection rules (unit-testable, reusable by a future server).</summary>
    public static class SpawnSelection
    {
        /// <summary>
        /// Index of the candidate whose last use is the oldest (0 = never used). Ties go to the lowest
        /// index, i.e. to the stable registry order. Returns -1 when there is no candidate.
        /// </summary>
        public static int LeastRecentlyUsed(IReadOnlyList<long> lastUsedStamps)
        {
            int best = -1;
            for (int i = 0; i < lastUsedStamps.Count; i++)
                if (best < 0 || lastUsedStamps[i] < lastUsedStamps[best]) best = i;
            return best;
        }

        /// <summary>Random roll in [0, n) used by <see cref="Choose"/> (tests may replace it to be deterministic).</summary>
        public static System.Func<int, int> Roll = n => rng.Next(n);
        static readonly System.Random rng = new();
        static readonly List<int> eligible = new();

        /// <summary>
        /// 2026-12-13 (user's request: "tiene que ser aleatorio"): the platform a player of <paramref name="team"/> gets is
        /// a RANDOM one among those of its team that are usable and not reserved by someone else, any floor. The one used
        /// last is left out when there is another choice, so two players spawning together never get the same platform and
        /// nobody reappears twice in a row on the same one. -1 when none.
        /// </summary>
        public static int Choose(IReadOnlyList<SpawnCandidate> candidates, Team team)
        {
            eligible.Clear();
            long newest = 0;
            for (int i = 0; i < candidates.Count; i++)
            {
                var c = candidates[i];
                if (c.Team != team || !c.Usable || c.ReservedByOther) continue;
                eligible.Add(i);
                if (c.LastUsed > newest) newest = c.LastUsed;
            }
            if (eligible.Count == 0) return -1;
            if (eligible.Count > 1 && newest > 0)
                for (int k = eligible.Count - 1; k >= 0; k--)
                    if (candidates[eligible[k]].LastUsed == newest) { eligible.RemoveAt(k); break; }
            return eligible[Mathf.Clamp(Roll(eligible.Count), 0, eligible.Count - 1)];
        }
    }
}
