using RoR2;
using System.Collections.Generic;
using UnityEngine;

namespace SkillPack
{
    // A visible zone: a ground outline ring, a translucent sphere and an outline overlay on every body inside it.
    public class ZoneVisual
    {
        GameObject root, sphere;
        readonly Color col;
        readonly Dictionary<CharacterBody, TemporaryOverlay> marked = new Dictionary<CharacterBody, TemporaryOverlay>();
        Material overlayMat;

        public ZoneVisual(Vector3 c, float r, Color color)
        {
            col = color;
            try
            {
                root = new GameObject("SkillPackZone");
                root.transform.position = c;
                // outline ring hugging the terrain
                var ring = root.AddComponent<LineRenderer>();
                ring.loop = true; ring.useWorldSpace = true; ring.widthMultiplier = 0.4f; ring.positionCount = 96;
                ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var src = Plugin.Load<Material>("RoR2/DLC1/MajorAndMinorConstruct/matMajorConstructBeam.mat");
                if (src) { var m = new Material(src); Tint(m, color); ring.sharedMaterial = m; }
                ring.startColor = ring.endColor = color;
                int mask = LayerIndex.world.mask;
                // The real zone is a sphere around c: where it meets the ground the circle is smaller if c floats above it.
                float hgt = 0f;
                if (Physics.Raycast(c + Vector3.up * 0.5f, Vector3.down, out var gh, 60f, mask, QueryTriggerInteraction.Ignore)) hgt = Mathf.Max(0f, c.y - gh.point.y);
                float rg = Mathf.Sqrt(Mathf.Max(0.25f, r * r - hgt * hgt));
                for (int i = 0; i < 96; i++)
                {
                    float a = i * Mathf.PI * 2f / 96f;
                    var p = c + new Vector3(Mathf.Cos(a) * rg, 0f, Mathf.Sin(a) * rg);
                    if (Physics.Raycast(p + Vector3.up * 10f, Vector3.down, out var h, 30f, mask, QueryTriggerInteraction.Ignore)) p = h.point;
                    ring.SetPosition(i, p + Vector3.up * 0.2f);
                }
                Object.Destroy(ring);   // the ground outline ring is gone: only the sphere and body outlines remain
                // translucent range sphere
                var sp = Plugin.Load<GameObject>("RoR2/Base/Common/TeamAreaIndicator, FullSphere.prefab");
                var sm = Plugin.Load<Material>("RoR2/Base/Nullifier/matNullifierZoneAreaIndicator.mat");
                if (sp)
                {
                    sphere = Object.Instantiate(sp, c, Quaternion.identity);
                    sphere.transform.localScale = Vector3.one;
                    foreach (var t in sphere.GetComponentsInChildren<TeamAreaIndicator>(true)) Object.Destroy(t);
                    // size it by its real mesh bounds so its edge sits exactly at the zone radius
                    float ext = 0f; bool any = false; Bounds bb = default;
                    foreach (var rd0 in sphere.GetComponentsInChildren<Renderer>(true)) { if (!any) { bb = rd0.bounds; any = true; } else bb.Encapsulate(rd0.bounds); }
                    if (any) ext = Mathf.Max(bb.extents.x, bb.extents.z);
                    sphere.transform.localScale = Vector3.one * (ext > 0.01f ? r / ext : r);
                    if (sm) foreach (var rd in sphere.GetComponentsInChildren<Renderer>(true))
                    {
                        var ms = new Material[rd.sharedMaterials.Length];
                        for (int i = 0; i < ms.Length; i++) { ms[i] = new Material(sm); Tint(ms[i], color); }
                        rd.sharedMaterials = ms;
                    }
                }
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Zone visual: " + e.Message); }
            var os = Plugin.Load<Material>("RoR2/Base/Common/matEnergyShield.mat");
            if (os) { overlayMat = new Material(os); Tint(overlayMat, color); }
        }

        // Smooth fade of the translucent sphere (0 = invisible, 1 = full), without changing its size.
        readonly Dictionary<Material, Dictionary<string, Color>> baseCols = new Dictionary<Material, Dictionary<string, Color>>();
        public void SetFade(float k)
        {
            if (!sphere) return;
            foreach (var rd in sphere.GetComponentsInChildren<Renderer>(true))
                foreach (var m in rd.sharedMaterials)
                {
                    if (!m) continue;
                    if (!baseCols.TryGetValue(m, out var d))
                    {
                        d = new Dictionary<string, Color>();
                        foreach (var p in new[] { "_TintColor", "_Color", "_EmColor" }) if (m.HasProperty(p)) d[p] = m.GetColor(p);
                        baseCols[m] = d;
                    }
                    foreach (var kv in d) m.SetColor(kv.Key, new Color(kv.Value.r * k, kv.Value.g * k, kv.Value.b * k, kv.Value.a * k));
                }
        }

        static void Tint(Material m, Color c)
        {
            foreach (var p in new[] { "_TintColor", "_Color", "_EmColor" }) if (m.HasProperty(p)) m.SetColor(p, new Color(c.r, c.g, c.b, m.GetColor(p).a));
        }

        // Keeps an outline overlay on exactly the bodies given.
        public void Mark(ICollection<CharacterBody> inside)
        {
            foreach (var b in new List<CharacterBody>(marked.Keys))
                if (!b || !inside.Contains(b)) { Unmark(b); }
            if (!overlayMat) return;
            foreach (var b in inside)
            {
                if (!b || marked.ContainsKey(b)) continue;
                try
                {
                    var mt = b.modelLocator ? b.modelLocator.modelTransform : null;
                    var model = mt ? mt.GetComponent<CharacterModel>() : null;
                    if (!model) continue;
                    var ov = b.gameObject.AddComponent<TemporaryOverlay>();
                    ov.duration = 60f; ov.animateShaderAlpha = true; ov.alphaCurve = AnimationCurve.Constant(0f, 1f, 0.6f);
                    ov.destroyComponentOnEnd = true; ov.originalMaterial = overlayMat;
                    ov.AddToCharacerModel(model);
                    marked[b] = ov;
                }
                catch { }
            }
        }

        void Unmark(CharacterBody b)
        {
            if (b && marked.TryGetValue(b, out var ov) && ov) { ov.RemoveFromCharacterModel(); Object.Destroy(ov); }
            marked.Remove(b);
        }

        public void Destroy()
        {
            foreach (var b in new List<CharacterBody>(marked.Keys)) Unmark(b);
            if (root) Object.Destroy(root);
            if (sphere) Object.Destroy(sphere);
        }
    }
}
