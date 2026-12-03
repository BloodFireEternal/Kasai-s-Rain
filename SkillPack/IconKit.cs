using RoR2.Skills;
using System;
using UnityEngine;

namespace SkillPack
{
    // Builds new skill icons by recolouring / combining the game's own icons at load time.
    public static class IconKit
    {
        public static Texture2D Read(Sprite s)
        {
            var tex = s.texture;
            var rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32);
            Graphics.Blit(tex, rt);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var r = s.textureRect;
            var o = new Texture2D((int)r.width, (int)r.height, TextureFormat.RGBA32, false);
            o.ReadPixels(new Rect(r.x, r.y, r.width, r.height), 0, 0);
            o.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            return o;
        }

        static Sprite ToSprite(Texture2D t) => Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f));

        public static Sprite Map(Sprite src, Func<Color, Color> f)
        {
            if (!src) return null;
            var t = Read(src);
            var px = t.GetPixels();
            for (int i = 0; i < px.Length; i++) { var a = px[i].a; var c = f(px[i]); c.a = a; px[i] = c; }
            t.SetPixels(px); t.Apply();
            return ToSprite(t);
        }

        // Light yellow version.
        public static Color LightYellow(Color c)
        {
            float l = c.grayscale;
            return Color.Lerp(new Color(0.55f, 0.45f, 0.08f), new Color(1f, 0.97f, 0.62f), Mathf.Clamp01(l * 1.15f));
        }

        // Black with red / yellow highlights.
        public static Color BlackRedYellow(Color c)
        {
            float l = Mathf.Clamp01(c.grayscale * 1.2f);
            if (l < 0.45f) return Color.Lerp(new Color(0.02f, 0.02f, 0.02f), new Color(0.75f, 0.08f, 0.04f), l / 0.45f);
            return Color.Lerp(new Color(0.75f, 0.08f, 0.04f), new Color(1f, 0.85f, 0.15f), (l - 0.45f) / 0.55f);
        }

        // Darkens bright, saturated parts (the missiles) while keeping the rest.
        public static Color Dark(Color c)
        {
            Color.RGBToHSV(c, out float h, out float s, out float v);
            return Color.HSVToRGB(h, Mathf.Clamp01(s * 0.7f), v * 0.28f);
        }

        // Yellow / orange parts become Loader blue.
        public static Color ToLoaderBlue(Color c)
        {
            Color.RGBToHSV(c, out float h, out float s, out float v);
            if (s > 0.2f && h > 0.02f && h < 0.22f) { var o = Color.HSVToRGB(0.58f, Mathf.Min(1f, s * 0.9f), v); o.a = c.a; return o; }
            return c;
        }

        // Top-left half from a, bottom-right half from b, split along the bottom-left / top-right diagonal.
        public static Sprite Split(Sprite a, Sprite b)
        {
            if (!a || !b) return a ? a : b;
            var ta = Read(a); var tb = Read(b);
            int w = ta.width, h = ta.height;
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w, v = (y + 0.5f) / h;
                    var ca = ta.GetPixel(x, y);
                    var cb = tb.GetPixelBilinear(u, v);
                    float k = Mathf.Clamp01((u - v) * 25f * 0.5f + 0.5f);   // 0 = top-left (a), 1 = bottom-right (b)
                    px[y * w + x] = Color.Lerp(ca, cb, k);
                }
            var o = new Texture2D(w, h, TextureFormat.RGBA32, false);
            o.SetPixels(px); o.Apply();
            return ToSprite(o);
        }

        public static Sprite Of(string skillDefKey, Func<Color, Color> f)
        {
            try { var s = Plugin.IconOf(skillDefKey); return s ? Map(s, f) : null; }
            catch (Exception e) { Plugin.Log.LogWarning("Icon " + skillDefKey + ": " + e.Message); return null; }
        }
    }
}
