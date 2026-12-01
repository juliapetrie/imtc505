using UnityEngine;
using UnityEngine.UI;

namespace Afterglow.UI
{
    /// <summary>
    /// A UI graphic that draws a rounded rectangle, either filled or as an outline.
    /// Size it with the RectTransform; tint it with Color. Works with Button transitions.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class AfterglowRoundedPanel : MaskableGraphic
    {
        [Tooltip("Corner radius in canvas units. Clamped to half the shortest side.")]
        [SerializeField] private float cornerRadius = 20f;

        [Tooltip("0 = filled shape. Above 0 = outline of this thickness.")]
        [SerializeField] private float borderThickness = 0f;

        [Tooltip("Smoothness of each corner.")]
        [Range(1, 32)]
        [SerializeField] private int cornerSegments = 10;

        public float CornerRadius
        {
            get => cornerRadius;
            set { cornerRadius = value; SetVerticesDirty(); }
        }

        public float BorderThickness
        {
            get => borderThickness;
            set { borderThickness = value; SetVerticesDirty(); }
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = GetPixelAdjustedRect();
            if (r.width <= 0f || r.height <= 0f) return;

            float radius = Mathf.Clamp(cornerRadius, 0f, Mathf.Min(r.width, r.height) * 0.5f);
            int seg = Mathf.Max(1, cornerSegments);
            Color32 c = color;

            if (borderThickness <= 0f)
            {
                // Filled: triangle fan from the centre.
                vh.AddVert(r.center, c, Vector2.zero);
                int count = AddOutline(vh, r, radius, seg, c);
                for (int i = 0; i < count; i++)
                    vh.AddTriangle(0, 1 + i, 1 + (i + 1) % count);
            }
            else
            {
                // Outline: strip between outer and inner rounded rects.
                float t = Mathf.Min(borderThickness, Mathf.Min(r.width, r.height) * 0.5f);
                Rect inner = new Rect(r.x + t, r.y + t, r.width - 2f * t, r.height - 2f * t);
                float innerRadius = Mathf.Max(0f, radius - t);

                int count = AddOutline(vh, r, radius, seg, c);
                AddOutline(vh, inner, innerRadius, seg, c);
                for (int i = 0; i < count; i++)
                {
                    int next = (i + 1) % count;
                    vh.AddTriangle(i, next, count + next);
                    vh.AddTriangle(count + next, count + i, i);
                }
            }
        }

        // Adds the perimeter points counter-clockwise, starting at the right edge. Returns point count.
        private static int AddOutline(VertexHelper vh, Rect r, float radius, int seg, Color32 c)
        {
            Vector2[] centres =
            {
                new Vector2(r.xMax - radius, r.yMax - radius), // top-right
                new Vector2(r.xMin + radius, r.yMax - radius), // top-left
                new Vector2(r.xMin + radius, r.yMin + radius), // bottom-left
                new Vector2(r.xMax - radius, r.yMin + radius), // bottom-right
            };

            int added = 0;
            for (int corner = 0; corner < 4; corner++)
            {
                float start = corner * 90f;
                for (int i = 0; i <= seg; i++)
                {
                    float a = (start + 90f * i / seg) * Mathf.Deg2Rad;
                    Vector2 p = centres[corner] + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
                    vh.AddVert(p, c, Vector2.zero);
                    added++;
                }
            }
            return added;
        }

#if UNITY_EDITOR
        protected override void OnValidate()
        {
            base.OnValidate();
            SetVerticesDirty();
        }
#endif
    }
}
