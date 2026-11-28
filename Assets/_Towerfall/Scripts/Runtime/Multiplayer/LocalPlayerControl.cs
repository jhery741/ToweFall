using System.Collections.Generic;
using Towerfall.Player;
using Towerfall.Player.Visual;
using Towerfall.Weapons;
using UnityEngine;

namespace Towerfall.Multiplayer
{
    /// <summary>
    /// Applies <see cref="PlayerIdentity.Control"/> to the player's existing components, without modifying them.
    ///
    /// Remote player: the components that read this machine's keyboard / mouse or own the screen are switched off —
    /// PrototypePlayerController (movement + look input), Bazooka (fire input), PlayerCameraMode (V key + camera
    /// placement), every Camera and AudioListener of the player, the crosshair canvas and every
    /// <see cref="ILocalInputConsumer"/> (weapon loadout, sword test input). The body, animator, IK, hold pose and
    /// colliders stay on, so the character is still drawn and can be hit; its transform will be driven from outside.
    ///
    /// Local player: the components get back exactly the enabled state they had when they were switched off
    /// (so a weapon swap made meanwhile, e.g. bazooka off while holding the sword, is respected).
    /// </summary>
    [DefaultExecutionOrder(-250)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerIdentity))]
    public sealed class LocalPlayerControl : MonoBehaviour
    {
        PlayerIdentity identity;
        bool started, remoteApplied;
        readonly List<(Behaviour behaviour, bool wasEnabled)> saved = new();
        readonly List<(GameObject go, bool wasActive)> savedObjects = new();

        public bool RemoteApplied => remoteApplied;

        void Awake() => identity = GetComponent<PlayerIdentity>();
        void OnEnable() { identity.ControlChanged += OnControlChanged; if (started) Apply(); }
        void OnDisable() => identity.ControlChanged -= OnControlChanged;
        void Start() { started = true; Apply(); }      // after every Awake of the player (crosshair canvas exists)

        void OnControlChanged(PlayerIdentity _) { if (started) Apply(); }

        /// <summary>Makes the components match the identity's control mode (idempotent).</summary>
        public void Apply()
        {
            bool remote = identity.Control == PlayerControl.Remote;
            if (remote == remoteApplied) return;
            if (remote) SwitchOff(); else Restore();
            remoteApplied = remote;
        }

        void SwitchOff()
        {
            saved.Clear(); savedObjects.Clear();
            void Off(Behaviour b) { if (b == null) return; saved.Add((b, b.enabled)); b.enabled = false; }

            foreach (var c in GetComponentsInChildren<ILocalInputConsumer>(true)) c.SetLocalInputEnabled(false);
            Off(GetComponent<PrototypePlayerController>());
            foreach (var b in GetComponentsInChildren<Bazooka>(true)) Off(b);
            foreach (var m in GetComponentsInChildren<PlayerCameraMode>(true)) Off(m);
            foreach (var c in GetComponentsInChildren<Camera>(true)) Off(c);
            foreach (var l in GetComponentsInChildren<AudioListener>(true)) Off(l);
            foreach (var x in GetComponentsInChildren<PlayerCrosshair>(true))
                if (x.Canvas != null) { savedObjects.Add((x.Canvas.gameObject, x.Canvas.gameObject.activeSelf)); x.Canvas.gameObject.SetActive(false); }
        }

        void Restore()
        {
            // reverse order: cameras before the camera mode, controller last (its OnEnable may ask for a respawn)
            for (int i = saved.Count - 1; i >= 0; i--) if (saved[i].behaviour != null) saved[i].behaviour.enabled = saved[i].wasEnabled;
            foreach (var (go, wasActive) in savedObjects) if (go != null) go.SetActive(wasActive);
            foreach (var c in GetComponentsInChildren<ILocalInputConsumer>(true)) c.SetLocalInputEnabled(true);
            saved.Clear(); savedObjects.Clear();
        }
    }
}
