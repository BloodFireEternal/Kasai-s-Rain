using RoR2;
using UnityEngine;

namespace SkillPack
{
    // The Artificer's own Ice Nova charge magic, recoloured to dark yellow Xi magic.
    public static class XiCastFx
    {
        // Dark-yellow magic orbs at both hands: the Artificer's own Nova Bomb charge magic, recoloured (particle start colours included).
        public static void Hands(Transform left, Transform right, float scale)
        {
            var src = Plugin.Load<GameObject>("RoR2/Base/Mage/ChargeMageLightningBomb.prefab");
            if (!src) { Plugin.Log.LogWarning("Hand magic prefab not found"); return; }
            foreach (var t in new[] { left, right })
            {
                if (!t) continue;
                try
                {
                    var go = Object.Instantiate(src, t);
                    go.transform.localPosition = Vector3.zero;
                    go.transform.localRotation = Quaternion.identity;
                    go.transform.localScale = Vector3.one * 0.55f * scale;
                    Yellow(go);
                    Object.Destroy(go, 1.6f);
                }
                catch (System.Exception e) { Plugin.Log.LogWarning("Hand magic fx: " + e.Message); }
            }
        }

        // Recolours renderers and forces every particle system to dark yellow.
        public static void Yellow(GameObject go)
        {
            XiColor.RecolorObject(go, XiColor.Yellow);
            var c = new Color(1f, 0.62f, 0.05f, 1f);
            foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
            {
                var m = ps.main; m.startColor = c;
                var col = ps.colorOverLifetime; col.enabled = false;
            }
            foreach (var l in go.GetComponentsInChildren<Light>(true)) Object.Destroy(l);   // no intense light from the charging
            foreach (var tr in go.GetComponentsInChildren<TrailRenderer>(true)) { tr.startColor = c; tr.endColor = new Color(c.r, c.g, c.b, 0f); }
        }

        public static GameObject Spawn(Transform parent, float scale)
        {
            try
            {
                var src = Plugin.Load<GameObject>("RoR2/Base/Mage/ChargeMageIceBomb.prefab");
                if (!src || !parent) return null;
                var go = Object.Instantiate(src, parent);
                go.transform.localPosition = Vector3.zero;
                go.transform.localScale = Vector3.one * scale;
                Yellow(go);
                return go;
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Xi cast fx: " + e.Message); return null; }
        }
    }
}
