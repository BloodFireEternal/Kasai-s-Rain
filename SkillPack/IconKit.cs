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

        public static Color Silver(Color c)
        {
            float l = c.r * 0.3f + c.g * 0.59f + c.b * 0.11f;
            float g = 0.3f + 0.7f * l;
            return new Color(g, g, Mathf.Min(1f, g * 1.05f), c.a);
        }

        // Upside-down copy of an icon.
        public static Sprite FlipV(Sprite src)
        {
            if (!src) return null;
            var t = Read(src);
            int w = t.width, h = t.height;
            var px = t.GetPixels(); var o = new Color[px.Length];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) o[(h - 1 - y) * w + x] = px[y * w + x];
            t.SetPixels(o); t.Apply();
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

        public static Sprite Map2(Sprite src, Func<float, Color, Color> f)
        {
            if (!src) return null;
            var t = Read(src);
            var px = t.GetPixels();
            for (int i = 0; i < px.Length; i++) { float u = ((i % t.width) + 0.5f) / t.width; var a = px[i].a; var c = f(u, px[i]); c.a = a; px[i] = c; }
            t.SetPixels(px); t.Apply();
            return ToSprite(t);
        }

        // Three-stop gradient (dark / mid / light) taken from a reference icon's own colours.
        public static Func<Color, Color> PaletteOf(Sprite reference)
        {
            var t = Read(reference);
            var sum = new Color[3]; var n = new float[3];
            foreach (var p in t.GetPixels())
            {
                if (p.a < 0.5f) continue;
                float l = p.grayscale; int b = l < 0.33f ? 0 : l < 0.66f ? 1 : 2;
                sum[b] += p; n[b] += 1f;
            }
            var st = new Color[3];
            for (int b = 0; b < 3; b++) st[b] = n[b] > 0 ? sum[b] / n[b] : new Color(b / 2f, b / 2f, b / 2f);
            return c =>
            {
                float l = Mathf.Clamp01(c.grayscale * 1.1f);
                return l < 0.5f ? Color.Lerp(st[0], st[1], l / 0.5f) : Color.Lerp(st[1], st[2], (l - 0.5f) / 0.5f);
            };
        }

        public static Color Gradient3(Color c, Color a, Color b, Color d)
        {
            float l = Mathf.Clamp01(c.grayscale * 1.1f);
            return l < 0.5f ? Color.Lerp(a, b, l / 0.5f) : Color.Lerp(b, d, (l - 0.5f) / 0.5f);
        }

        public static Color Hue(Color c, float hue, float sMul = 1f)
        {
            Color.RGBToHSV(c, out _, out float s, out float v);
            return Color.HSVToRGB(hue, Mathf.Clamp01(s * sMul), v);
        }

        public static Color Saturate(Color c, float k)
        {
            Color.RGBToHSV(c, out float h, out float s, out float v);
            return Color.HSVToRGB(h, Mathf.Clamp01(s * k), Mathf.Clamp01(v * 1.05f));
        }

        // Black and white with a slight bit of purple.
        public static Color GreyPurple(Color c)
        {
            float l = c.grayscale;
            return new Color(l * 0.95f + 0.04f, l * 0.9f, l * 1.0f + 0.07f);
        }

        // Recolour only the saturated "symbol" pixels.
        public static Color Symbol(Color c, float hue)
        {
            Color.RGBToHSV(c, out _, out float s, out float v);
            if (s < 0.3f || v < 0.35f) return c;
            return Color.HSVToRGB(hue, Mathf.Min(1f, s + 0.1f), v);
        }

        public static void Dump(string name, Sprite s)
        {
            try
            {
                if (!s) return;
                var dir = System.IO.Path.Combine(BepInEx.Paths.BepInExRootPath, "IconPreview");
                System.IO.Directory.CreateDirectory(dir);
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, name + ".png"), ImageConversion.EncodeToPNG(s.texture));
            }
            catch (Exception e) { Plugin.Log.LogWarning("Icon dump " + name + ": " + e.Message); }
        }

        public static Sprite Of(string skillDefKey, Func<Color, Color> f)
        {
            try { var s = Plugin.IconOf(skillDefKey); return s ? Map(s, f) : null; }
            catch (Exception e) { Plugin.Log.LogWarning("Icon " + skillDefKey + ": " + e.Message); return null; }
        }
    }
}
