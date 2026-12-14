using Towerfall.Netcode;
using UnityEngine;

namespace Towerfall.NetGame
{
    /// <summary>
    /// The roulette wheel on the bridge (PF_AbilityRoulette, placed by NetAbilityRoulette where the flag was). Render
    /// only: no collider, no Rigidbody, it never blocks players or shots. Two faces, one towards each tower; each turns
    /// clockwise for whoever looks at it, so from both sides the section under the top pointer is the synchronised
    /// result. During the active minute the pointer glows with the colour of the ability.
    /// </summary>
    public sealed class RouletteView : MonoBehaviour
    {
        [SerializeField] Transform frontPivot;
        [SerializeField] Transform backPivot;
        [SerializeField] Renderer[] faces;
        [SerializeField] Renderer pointer;

        MaterialPropertyBlock block;
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap"), MainTex = Shader.PropertyToID("_MainTex"), BaseColor = Shader.PropertyToID("_BaseColor");
        Color pointerColor;

        public float ShownRotation { get; private set; }

        void Start()
        {
            block = new MaterialPropertyBlock();
            foreach (var f in faces)
            {
                if (f == null) continue;
                f.GetPropertyBlock(block);
                // 2026-12-12: the same identity as the HUD wheel (14 equal segments by rarity); the old one if the skin is missing
                var tex = HudSkin.Instance != null && HudSkin.Instance.WheelBridge != null ? HudSkin.Instance.WheelBridge : RouletteArt.Wheel;
                block.SetTexture(BaseMap, tex);
                block.SetTexture(MainTex, tex);
                f.SetPropertyBlock(block);
            }
            if (pointer != null) pointerColor = pointer.sharedMaterial.HasProperty(BaseColor) ? pointer.sharedMaterial.GetColor(BaseColor) : Color.red;
        }

        void LateUpdate()
        {
            var r = NetAbilityRoulette.Instance;
            if (r == null || !r.IsSpawned) return;
            // the drawn wheel: 14 equal segments, stops on this player's result (the logic wheel, r.Rotation, is unchanged)
            float rot = HudSkin.Instance != null && HudSkin.Instance.WheelBridge != null ? RouletteVisual.Rotation(r) : r.Rotation;
            ShownRotation = rot;
            if (frontPivot != null) frontPivot.localRotation = Quaternion.Euler(0f, 0f, -rot);
            if (backPivot != null) backPivot.localRotation = Quaternion.Euler(0f, 180f, 0f) * Quaternion.Euler(0f, 0f, -rot);
            if (pointer != null)
            {
                bool active = r.Phase == RouletteRules.Phase.Active;
                float pulse = active ? 0.5f + 0.5f * Mathf.Sin(Time.time * 6f) : 0f;
                pointer.GetPropertyBlock(block);
                block.SetColor(BaseColor, active ? Color.Lerp(pointerColor, PowerupIcons.Tint(r.Current), pulse) : pointerColor);
                pointer.SetPropertyBlock(block);
            }
        }
    }
}
