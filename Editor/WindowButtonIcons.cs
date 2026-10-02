using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Ivaj.ClassicEditor
{
    // Close / maximise / restore glyphs for the floating window buttons, drawn the way the Unity 2022 editor showed them:
    // 16px (32px on high-DPI screens), a light grey glyph on the dark skin and a dark grey one on the light skin.
    // Generated here from simple geometry (supersampled for anti-aliasing), so no image files are needed.
    internal static class WindowButtonIcons
    {
        public enum Glyph
        {
            Close,
            Maximize,
            Restore
        }

        private const int Supersampling = 8;
        private static readonly Color DarkSkinColor = new Color32(0xC4, 0xC4, 0xC4, 0xFF);
        private static readonly Color LightSkinColor = new Color32(0x56, 0x56, 0x56, 0xFF);

        private static readonly Dictionary<(Glyph, int, bool), Texture2D> cache = new Dictionary<(Glyph, int, bool), Texture2D>();

        public static Texture2D Get(Glyph glyph)
        {
            int scale = EditorGUIUtility.pixelsPerPoint > 1.25f ? 2 : 1;
            bool dark = EditorGUIUtility.isProSkin;
            if (cache.TryGetValue((glyph, scale, dark), out Texture2D texture) && texture != null)
                return texture;

            texture = Build(glyph, scale, dark ? DarkSkinColor : LightSkinColor);
            cache[(glyph, scale, dark)] = texture;
            return texture;
        }

        private delegate bool Inside(float x, float y);

        private static Texture2D Build(Glyph glyph, int scale, Color color)
        {
            int size = 16 * scale;
            float k = scale;
            float radius = scale == 1 ? 1.2f : 2.1f;

            Inside inside;
            switch (glyph)
            {
                case Glyph.Close:
                    // Two diagonals between (4.55, 4.55) and (11.45, 11.45), 1.5px thick (at 1x)
                    float a = 4.55f * k, b = size - 4.55f * k, half = 0.75f * k;
                    inside = (x, y) => Mathf.Min(SegmentDistance(x, y, a, a, b, b), SegmentDistance(x, y, b, a, a, b)) <= half;
                    break;
                case Glyph.Maximize:
                    // A 10px window: 3px title bar, 1px sides and bottom
                    inside = (x, y) => Frame(x, y, 3 * k, 3 * k, 13 * k, 13 * k, radius, 3 * k, k, k);
                    break;
                default:
                    // An 8px window in front of the right and bottom edges of another one, 2px behind
                    inside = (x, y) => Frame(x, y, 3 * k, 3 * k, 11 * k, 11 * k, radius, 3 * k, k, k) ||
                                       (Frame(x, y, 5 * k, 5 * k, 13 * k, 13 * k, radius, 0, k, k) && (x >= 12 * k || y >= 12 * k));
                    break;
            }

            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int covered = 0;
                    for (int sy = 0; sy < Supersampling; sy++)
                        for (int sx = 0; sx < Supersampling; sx++)
                            if (inside(x + (sx + 0.5f) / Supersampling, y + (sy + 0.5f) / Supersampling))
                                covered++;

                    Color c = color;
                    c.a = covered / (float)(Supersampling * Supersampling);
                    pixels[(size - 1 - y) * size + x] = c; // texture rows start at the bottom
                }
            }

            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            return texture;
        }

        // A rounded rectangle outline with the given bar thicknesses (top, sides, bottom)
        private static bool Frame(float x, float y, float left, float top, float right, float bottom, float radius,
                                  float topBar, float sides, float bottomBar)
        {
            if (x < left || x > right || y < top || y > bottom)
                return false;

            float cx = Mathf.Clamp(x, left + radius, right - radius);
            float cy = Mathf.Clamp(y, top + radius, bottom - radius);
            if ((x - cx) * (x - cx) + (y - cy) * (y - cy) > radius * radius)
                return false;

            bool hole = x >= left + sides && x <= right - sides && y >= top + topBar && y <= bottom - bottomBar;
            return !hole;
        }

        private static float SegmentDistance(float x, float y, float ax, float ay, float bx, float by)
        {
            float abx = bx - ax, aby = by - ay;
            float t = Mathf.Clamp01(((x - ax) * abx + (y - ay) * aby) / (abx * abx + aby * aby));
            float dx = x - ax - abx * t, dy = y - ay - aby * t;
            return Mathf.Sqrt(dx * dx + dy * dy);
        }
    }
}
