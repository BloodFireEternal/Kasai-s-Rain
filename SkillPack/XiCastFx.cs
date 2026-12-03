using RoR2;
using UnityEngine;

namespace SkillPack
{
    // The Artificer's own Ice Nova charge magic, recoloured to dark yellow Xi magic.
    public static class XiCastFx
    {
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
