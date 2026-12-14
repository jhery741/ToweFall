using Towerfall.Combat;
using UnityEngine;

namespace Towerfall.Audio
{
    /// <summary>
    /// Explosions (2026-12-13): one sound per explosion effect shown on this machine (host and clients see each explosion
    /// exactly once), chosen by its kind: rocket, bomb (mega bomb by its doubled radius), mine, meteor.
    /// </summary>
    public static class ExplosionAudio
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Hook() { ExplosionSystem.EffectShownKind -= OnEffect; ExplosionSystem.EffectShownKind += OnEffect; }

        public static int Played { get; private set; }

        static void OnEffect(Vector3 at, float radius, PushKind kind)
        {
            string id = kind switch
            {
                PushKind.Bomb => radius >= 8f ? "exp_mega" : "exp_bomb",
                PushKind.Mine => "exp_mine",
                PushKind.Meteor => "exp_meteor",
                _ => "exp_rocket",
            };
            Played++;
            Sfx.Play(id, at, 1f, Mathf.Lerp(1.05f, 0.9f, Mathf.InverseLerp(3f, 10f, radius)));
        }
    }
}
