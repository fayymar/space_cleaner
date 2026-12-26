using System.Collections.Generic;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// V2.4: the line icons of the HUD (<see cref="VectorIcon"/>) as white textures for the immediate-mode screens (shop
    /// terminal). Each icon is drawn once from the same strokes, so the HUD and the terminal always show the same picture.
    /// </summary>
    public static class HudIconTexture
    {
        private static readonly Dictionary<(HudIcon, int), Texture2D> Cache = new Dictionary<(HudIcon, int), Texture2D>();

        /// <summary>Draws the icon ahead of its first use. False when it was ready already.</summary>
        public static bool Prepare(HudIcon icon, int size)
        {
            if (Cache.TryGetValue((icon, size), out var tex) && tex != null)
            {
                return false;
            }

            Get(icon, size);
            return true;
        }

        public static Texture2D Get(HudIcon icon, int size)
        {
            if (Cache.TryGetValue((icon, size), out var tex) && tex != null)
            {
                return tex;
            }

            tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "HudIcon_" + icon,
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            tex.SetPixels32(Draw(VectorIcon.ShapeOf(icon), size));
            tex.Apply(false, true);
            Cache[(icon, size)] = tex;
            return tex;
        }

        private static Color32[] Draw(Vector2[][] strokes, int size)
        {
            var px = new Color32[size * size];
            for (int i = 0; i < px.Length; i++)
            {
                px[i] = new Color32(255, 255, 255, 0);
            }

            if (strokes == null)
            {
                return px;
            }

            float half = size * 0.5f, scale = size * 0.42f, r = Mathf.Max(1f, size * 0.018f);
            foreach (var line in strokes)
            {
                for (int k = 0; k + 1 < line.Length; k++)
                {
                    Segment(px, size, line[k] * scale + new Vector2(half, half), line[k + 1] * scale + new Vector2(half, half), r);
                }
            }

            return px;
        }

        /// <summary>One anti-aliased stroke with round ends.</summary>
        private static void Segment(Color32[] px, int size, Vector2 a, Vector2 b, float r)
        {
            int x0 = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(a.x, b.x) - r - 1f), 0, size - 1), x1 = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(a.x, b.x) + r + 1f), 0, size - 1);
            int y0 = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(a.y, b.y) - r - 1f), 0, size - 1), y1 = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(a.y, b.y) + r + 1f), 0, size - 1);
            var d = b - a;
            float len2 = Mathf.Max(1e-6f, d.sqrMagnitude);
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, d) / len2);
                    byte alpha = (byte)(255f * Mathf.Clamp01(r + 0.5f - Vector2.Distance(p, a + d * t)));
                    int i = y * size + x;
                    if (alpha > px[i].a)
                    {
                        px[i].a = alpha;
                    }
                }
            }
        }
    }
}
