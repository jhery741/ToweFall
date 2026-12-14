using System.Collections.Generic;
using UnityEngine;

namespace Towerfall.Netcode
{
    /// <summary>
    /// Materials for the match's runtime visuals (meteors, crates, mines, rope, sparks, wind...). They are assets
    /// referenced here (built by NetMatchExtrasBuilder) so a player build always contains their shaders: Shader.Find
    /// at runtime returns null in builds for stripped shaders (lesson of the sword markers).
    /// Lives on PF_NetMatch; <see cref="NetFx"/> uses the first instance found.
    /// </summary>
    public sealed class NetFxLibrary : MonoBehaviour
    {
        public Material glow;        // URP Unlit, opaque, colour via _BaseColor (property blocks)
        public Material additive;    // URP Particles/Unlit, additive (trails, sparks, beams, wind, rope)
        public Material lit;         // URP Lit (crate, mine body)
        public static NetFxLibrary Instance { get; private set; }
        void Awake() => Instance = this;
        void OnDestroy() { if (Instance == this) Instance = null; }
    }
}
