using Towerfall.Multiplayer;
using Unity.Netcode;
using UnityEngine;

namespace Towerfall.Netcode
{
    /// <summary>Locomotion / presentation state of a player, as sent by its owner.</summary>
    public struct NetMotion : INetworkSerializeByMemcpy
    {
        public Vector3 velocity;     // world, m/s (horizontal + vertical: walk, run, jump, fall)
        public float pitch;          // aim, degrees, + = up
        public int shotSequence;     // +1 per bazooka shot (fire animation)
        public byte grounded;
        public byte presence;        // PlayerPresence
    }

    /// <summary>
    /// Sends the owner's locomotion state to everyone else (owner-written NetworkVariable, at most
    /// <see cref="SendRate"/> per second and only when it changed). Position and yaw already travel through the
    /// NetworkTransform; this adds what the animation needs: velocity (walk / run / jump / fall), grounded, aim pitch,
    /// life state and shots. On the other machines the values go into PlayerStateSampler, which PlayerVisualDriver
    /// reads for remote players, so the existing Animator and its parameters are reused as they are.
    /// Only the owner can write it (NetworkVariableWritePermission.Owner): nobody can change another player's state.
    /// </summary>
    [RequireComponent(typeof(PlayerStateSampler))]
    public sealed class NetPlayerState : NetworkBehaviour
    {
        public const float SendRate = 15f;

        public readonly NetworkVariable<NetMotion> Motion = new(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        PlayerStateSampler sampler;
        float nextSend;
        NetMotion lastSent;
        public int Received { get; private set; }

        void Awake() => sampler = GetComponent<PlayerStateSampler>();

        public override void OnNetworkSpawn()
        {
            if (IsOwner) return;
            Motion.OnValueChanged += OnMotion;
            OnMotion(default, Motion.Value);
        }

        public override void OnNetworkDespawn() { if (!IsOwner) Motion.OnValueChanged -= OnMotion; }

        void Update()
        {
            if (!IsSpawned || !IsOwner || Time.unscaledTime < nextSend) return;
            var c = sampler.Current;
            var m = new NetMotion
            {
                velocity = c.velocity, pitch = c.aimPitch, shotSequence = c.shotSequence,
                grounded = (byte)(c.grounded ? 1 : 0), presence = (byte)c.presence,
            };
            bool changed = m.shotSequence != lastSent.shotSequence || m.grounded != lastSent.grounded || m.presence != lastSent.presence
                           || (m.velocity - lastSent.velocity).sqrMagnitude > 0.04f || Mathf.Abs(m.pitch - lastSent.pitch) > 1f;
            if (!changed) return;
            nextSend = Time.unscaledTime + 1f / SendRate;
            lastSent = m;
            Motion.Value = m;
        }

        void OnMotion(NetMotion previous, NetMotion m)
        {
            Received++;
            sampler.Push(new PlayerStateSnapshot
            {
                position = transform.position, yaw = transform.eulerAngles.y,
                velocity = m.velocity, aimPitch = m.pitch, grounded = m.grounded != 0,
                presence = (PlayerPresence)m.presence, shotSequence = m.shotSequence,
            });
        }
    }
}
