using System;
using System.Collections.Generic;
using UnityEngine;

namespace Towerfall.Destruction
{
    /// <summary>Health and density per piece kind (the second token of a piece name, e.g. "B_SlabA_1_4_6").</summary>
    [CreateAssetMenu(menuName = "Towerfall/Block Material Table", fileName = "BlockMaterials")]
    public sealed class BlockMaterialTable : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            public string Kind;
            public float MaxHp;
            [Tooltip("Mass per unit of volume, used for falling sections.")]
            public float Density;
        }

        [Tooltip("Health of the island anchor core (overrides the Rock entry).")]
        public float AnchorHp = 450f;

        public float DefaultHp = 100f;
        public float DefaultDensity = 2f;
        public List<Entry> Entries = new();

        Dictionary<string, Entry> lookup;

        public float GetHp(string kind) => Find(kind, out var e) ? e.MaxHp : DefaultHp;
        public float GetDensity(string kind) => Find(kind, out var e) ? e.Density : DefaultDensity;

        bool Find(string kind, out Entry entry)
        {
            if (lookup == null || lookup.Count != Entries.Count)
            {
                lookup = new Dictionary<string, Entry>(StringComparer.Ordinal);
                foreach (var e in Entries) lookup[e.Kind] = e;
            }
            return lookup.TryGetValue(kind, out entry);
        }

        void OnValidate() => lookup = null;

        /// <summary>Approved prototype values.</summary>
        public void ResetToDefaults()
        {
            AnchorHp = 450f;
            DefaultHp = 100f;
            DefaultDensity = 2f;
            Entries = new List<Entry>
            {
                new() { Kind = "StoneA", MaxHp = 100f, Density = 2.4f },
                new() { Kind = "StoneB", MaxHp = 100f, Density = 2.4f },
                new() { Kind = "StoneC", MaxHp = 100f, Density = 2.4f },
                new() { Kind = "StoneDark", MaxHp = 130f, Density = 2.6f },
                new() { Kind = "PillarCap", MaxHp = 130f, Density = 2.6f },
                new() { Kind = "Trim", MaxHp = 130f, Density = 2.6f },
                new() { Kind = "SlabA", MaxHp = 80f, Density = 2.4f },
                new() { Kind = "SlabB", MaxHp = 80f, Density = 2.4f },
                new() { Kind = "SlabC", MaxHp = 80f, Density = 2.4f },
                new() { Kind = "StairStep", MaxHp = 80f, Density = 2.4f },
                new() { Kind = "EntryStep", MaxHp = 80f, Density = 2.4f },
                new() { Kind = "Path", MaxHp = 80f, Density = 2.2f },
                new() { Kind = "Grass", MaxHp = 60f, Density = 1.6f },
                new() { Kind = "Dirt", MaxHp = 60f, Density = 1.6f },
                new() { Kind = "Rock", MaxHp = 150f, Density = 2.7f },
                new() { Kind = "Wood", MaxHp = 50f, Density = 0.7f },
                // Decorations: break with any damage.
                new() { Kind = "Banner", MaxHp = 1f, Density = 0.3f },
                new() { Kind = "Torch", MaxHp = 1f, Density = 0.5f },
                new() { Kind = "Bush", MaxHp = 1f, Density = 0.4f },
                new() { Kind = "Crystal", MaxHp = 1f, Density = 2f },
            };
            lookup = null;
        }

        public static BlockMaterialTable CreateDefault()
        {
            var t = CreateInstance<BlockMaterialTable>();
            t.name = "BlockMaterials (defaults)";
            t.ResetToDefaults();
            return t;
        }
    }
}
