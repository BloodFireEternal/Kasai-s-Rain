using RoR2;
using UnityEngine;

namespace SkillPack
{
    // The Artificer's own Ice Nova charge magic, recoloured to dark yellow Xi magic.
    public static class XiCastFx
    {
        // The Ice Wall's own hand magic (the two spreading bursts at each hand), recoloured dark yellow.
        public static void Hands(Transform left, Transform right, float scale)
        {
            var src = Plugin.StaticOf<GameObject>("EntityStates.Mage.Weapon.PrepWall", "muzzleflashEffect");
            if (!src) { Plugin.Log.LogWarning("Ice Wall hand effect not found"); return; }
            foreach (var t in new[] { left, right })
            {
                if (!t) continue;
                try
                {
                    var go = Object.Instantiate(src, t);
                    go.transform.localPosition = Vector3.zero;
                    go.transform.localScale = Vector3.one * scale;
                    XiColor.RecolorObject(go, c => XiColor.Shift(c));
                    Object.Destroy(go, 2f);
                }
                catch (System.Exception e) { Plugin.Log.LogWarning("Ice Wall hand fx: " + e.Message); }
            }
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
                XiColor.RecolorObject(go, c => XiColor.Shift(c));
                return go;
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Xi cast fx: " + e.Message); return null; }
        }
    }
}
