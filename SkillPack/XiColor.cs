using RoR2;
using UnityEngine;

namespace SkillPack
{
    // Recolors the Xi skills to the Xi Construct's own colors, read from the game at startup
    // (its brightest emissive material), so nothing is hand-picked. Falls back to cyan.
    public static class XiColor
    {
        public static float Hue = 0.5f;        // fallback: cyan
        public static float Saturation = 0.8f;

        // Called once at registration; the work happens when the body catalog is ready.
        public static void Apply()
        {
            BodyCatalog.availability.CallWhenAvailable(() =>
            {
                try { Resolve(); } catch (System.Exception e) { Plugin.Log.LogWarning("Xi color lookup failed, using cyan: " + e.Message); }
                try { Recolor(); } catch (System.Exception e) { Plugin.Log.LogError("Xi recolor failed: " + e); }
            });
        }

        static void Resolve()
        {
            var prefab = BodyCatalog.FindBodyPrefab("MegaConstructBody");   // the Xi Construct
            if (!prefab) { Plugin.Log.LogWarning("Xi Construct body not found, using cyan."); return; }

            float best = 0f; Color bestColor = Color.clear;
            foreach (var r in prefab.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                {
                    if (!m) continue;
                    foreach (var prop in new[] { "_EmColor", "_TintColor", "_Color" })
                    {
                        if (!m.HasProperty(prop)) continue;
                        var c = m.GetColor(prop);
                        Color.RGBToHSV(c, out _, out float s, out float v);
                        float score = s * v * c.a;   // saturated and bright wins; greys score ~0
                        if (score > best) { best = score; bestColor = c; }
                    }
                }
            if (best <= 0.05f) { Plugin.Log.LogWarning("Xi Construct has no saturated color, using cyan."); return; }

            Color.RGBToHSV(bestColor, out Hue, out Saturation, out _);
            Plugin.Log.LogInfo("Xi color from Xi Construct: hue " + Hue.ToString("0.00") + ", saturation " + Saturation.ToString("0.00"));
        }

        static void Recolor()
        {
            if (XiSkills.Bolt) XiSkills.Bolt.icon = RecolorSprite(XiSkills.Bolt.icon);
            if (XiSkills.Beam) XiSkills.Beam.icon = RecolorSprite(XiSkills.Beam.icon);
            if (XiSkills.Barrier) XiSkills.Barrier.icon = RecolorSprite(XiSkills.Barrier.icon);
            if (XiSkills.BarrierPrefab) RecolorShield(XiSkills.BarrierPrefab);
        }

        // Move a color's hue to the Xi hue, keeping its brightness and (mostly) its saturation; greys stay grey.
        public static Color Shift(Color c)
        {
            Color.RGBToHSV(c, out _, out float s, out float v);
            if (s < 0.15f) return c;
            var o = Color.HSVToRGB(Hue, Mathf.Lerp(s, Saturation, 0.5f), v);
            o.a = c.a;
            return o;
        }

        // Copies the sprite's texture through the GPU (so it works even if the texture is not readable) and recolors the copy.
        static Sprite RecolorSprite(Sprite src)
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
            for (int i = 0; i < px.Length; i++) if (px[i].a > 0f) px[i] = Shift(px[i]);
            copy.SetPixels(px);
            copy.Apply();
            return Sprite.Create(copy, src.rect, new Vector2(0.5f, 0.5f), src.pixelsPerUnit);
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
