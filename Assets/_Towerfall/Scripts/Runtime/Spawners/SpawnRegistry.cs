using System;
using System.Collections.Generic;
using Towerfall.Gameplay;
using UnityEngine;

namespace Towerfall.Spawners
{
    /// <summary>
    /// Read-only view of the spawn platforms under this object, per team. It only identifies the
    /// platforms and their state; choosing where a player respawns is future logic (not here).
    /// </summary>
    public sealed class SpawnRegistry : MonoBehaviour
    {
        readonly List<SpawnPlatform> all = new();

        public IReadOnlyList<SpawnPlatform> All => all;

        /// <summary>Raised whenever a platform changes state (Available / Unavailable / Lost).</summary>
        public event Action<SpawnPlatform, SpawnState> PlatformStateChanged;

        // Runtime-only ownership: the single SpawnPlatformPhysics allowed to push these platforms.
        // An instance field that is never serialized, so it starts empty on every scene load and can
        // never survive into a scene file or across Play Mode sessions.
        [NonSerialized] SpawnPlatformPhysics owner;

        /// <summary>The physics system currently handling this registry (null when none).</summary>
        public SpawnPlatformPhysics Owner => owner;

        /// <summary>Reserves the registry for <paramref name="system"/>: true if it was free or already its own.</summary>
        internal bool TryClaim(SpawnPlatformPhysics system)
        {
            if (system == null) return false;
            if (owner == null || ReferenceEquals(owner, system))
            {
                owner = system;
                return true;
            }
            return false;
        }

        /// <summary>Frees the registry, only if <paramref name="system"/> is exactly its current owner.</summary>
        internal void Release(SpawnPlatformPhysics system)
        {
            if (system != null && ReferenceEquals(owner, system)) owner = null;
        }

        void Awake()
        {
            GetComponentsInChildren(true, all);
            all.Sort((a, b) => a.Team != b.Team ? a.Team.CompareTo(b.Team)
                             : a.Level != b.Level ? a.Level.CompareTo(b.Level) : a.Corner.CompareTo(b.Corner));
            foreach (var p in all) p.StateChanged += (platform, state) => PlatformStateChanged?.Invoke(platform, state);
        }

        public int Count(Team team, SpawnState state)
        {
            int c = 0;
            foreach (var p in all)
                if (p.Team == team && p.State == state) c++;
            return c;
        }

        /// <summary>Platforms of the team that are not lost (available or only temporarily unavailable).</summary>
        public int CountNotLost(Team team)
        {
            int c = 0;
            foreach (var p in all)
                if (p.Team == team && p.State != SpawnState.Lost) c++;
            return c;
        }

        public void GetAvailable(Team team, List<SpawnPlatform> result)
        {
            result.Clear();
            foreach (var p in all)
                if (p.Team == team && p.State == SpawnState.Available) result.Add(p);
        }
    }
}
