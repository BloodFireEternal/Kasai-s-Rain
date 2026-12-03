using RoR2;
using UnityEngine;

namespace SkillPack
{
    // The Xi Construct is dark metal with a yellow techno glow, so the Xi skills (icons and barrier) are recolored yellow.
    public static class XiColor
    {
        public const float Hue = 0.125f;        // deep yellow
        public const float Saturation = 0.9f;

        public static void Apply()
        {
            try { Recolor(); } catch (System.Exception e) { Plugin.Log.LogError("Xi recolor failed: " + e); }
        }

        static void Recolor()
        {
            if (XiSkills.Bolt) XiSkills.Bolt.icon = RecolorSprite(XiSkills.Bolt.icon);
            if (XiSkills.Beam) XiSkills.Beam.icon = RecolorSprite(XiSkills.Beam.icon);
            if (XiSkills.Barrier) XiSkills.Barrier.icon = RecolorSprite(XiSkills.Barrier.icon);
            if (XiSkills.BarrierPrefab) RecolorShield(XiSkills.BarrierPrefab);
        }

        // Move a color's hue to yellow, keeping its brightness; greys stay grey.
        public static Color Shift(Color c)
        {
            Color.RGBToHSV(c, out _, out float s, out float v);
            if (s < 0.15f) return c;
            var o = Color.HSVToRGB(Hue, Mathf.Lerp(s, Saturation, 0.6f), v * 0.9f);
            o.a = c.a;
            return o;
        }

        // Copies the sprite's texture through the GPU (so it works even if the texture is not readable) and recolors the copy.
        static Sprite RecolorSprite(Sprite src) => RecolorSprite(src, Shift);

        public static Sprite RecolorSprite(Sprite src, System.Func<Color, Color> f)
        {
            if (!src) return src;
            var tex = src.texture;
            var rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32);
            Graphics.Blit(tex, rt);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var copy = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0);
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);

            var px = copy.GetPixels();
            for (int i = 0; i < px.Length; i++) if (px[i].a > 0f) px[i] = f(px[i]);
            copy.SetPixels(px);
            copy.Apply();
            return Sprite.Create(copy, src.rect, new Vector2(0.5f, 0.5f), src.pixelsPerUnit);
        }

        // Recolor every material, particle and light under an object with an arbitrary colour function (materials are copied).
        public static void RecolorObject(GameObject go, System.Func<Color, Color> f)
        {
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                var copies = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < copies.Length; i++)
                {
                    var m = r.sharedMaterials[i];
                    if (!m) continue;
                    copies[i] = new Material(m);
                    foreach (var prop in new[] { "_TintColor", "_Color", "_EmColor" })
                        if (copies[i].HasProperty(prop)) copies[i].SetColor(prop, f(copies[i].GetColor(prop)));
                }
                r.sharedMaterials = copies;
            }
            foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
            { var main = ps.main; main.startColor = f(main.startColor.color); }
            foreach (var l in go.GetComponentsInChildren<Light>(true)) l.color = f(l.color);
        }

        // Recolor the barrier's materials (on copies, so the Engineer's own shield is untouched) and particles.
        static void RecolorShield(GameObject shield)
        {
            foreach (var r in shield.GetComponentsInChildren<Renderer>(true))
            {
                var copies = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < copies.Length; i++)
                {
                    var m = r.sharedMaterials[i];
                    if (!m) continue;
                    copies[i] = new Material(m);
                    foreach (var prop in new[] { "_TintColor", "_Color", "_EmColor" })
                        if (copies[i].HasProperty(prop)) copies[i].SetColor(prop, Shift(copies[i].GetColor(prop)));
                }
                r.sharedMaterials = copies;
            }
            foreach (var ps in shield.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = ps.main;
                main.startColor = Shift(main.startColor.color);
            }
        }
    }
}
