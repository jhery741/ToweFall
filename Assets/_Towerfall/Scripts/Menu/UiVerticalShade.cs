using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Towerfall.Menu
{
    /// <summary>
    /// Vertical shading of a UI text or image (2026-12-13): each vertex colour is multiplied by a colour that goes from
    /// <see cref="top"/> to <see cref="bottom"/> over the graphic's height (the logo letters: light top, deeper bottom),
    /// keeping their own hue (rich-text colours included).
    /// </summary>
    public sealed class UiVerticalShade : BaseMeshEffect
    {
        [SerializeField] Color top = Color.white;
        [SerializeField] Color bottom = new(0.72f, 0.72f, 0.78f, 1f);
        static readonly List<UIVertex> verts = new();

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive() || vh.currentVertCount == 0) return;
            verts.Clear();
            vh.GetUIVertexStream(verts);
            float min = float.MaxValue, max = float.MinValue;
            foreach (var v in verts) { min = Mathf.Min(min, v.position.y); max = Mathf.Max(max, v.position.y); }
            float h = Mathf.Max(1e-3f, max - min);
            for (int i = 0; i < verts.Count; i++)
            {
                var v = verts[i];
                var m = Color.Lerp(bottom, top, (v.position.y - min) / h);
                Color c = v.color;
                v.color = new Color(c.r * m.r, c.g * m.g, c.b * m.b, c.a * m.a);
                verts[i] = v;
            }
            vh.Clear();
            vh.AddUIVertexTriangleStream(verts);
        }
    }
}
