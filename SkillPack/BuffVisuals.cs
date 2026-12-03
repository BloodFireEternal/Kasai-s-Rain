using RoR2;
using UnityEngine;
using UnityEngine.Networking;

namespace SkillPack
{
    // Buff-driven visuals, so they exist on every player's machine and are always parented to the affected body.
    public static class BuffVisuals
    {
        static bool done;
        public static void Init()
        {
            if (done) return;
            done = true;
            var scanner = new GameObject("SkillPackBuffScanner");
            Object.DontDestroyOnLoad(scanner);
            scanner.AddComponent<BuffScanner>();
            CharacterBody.onBuffFirstStackGained += (body, def) =>
            {
                if (!body || def == null) return;
                if (def == GeoLockSkill.Buff && !body.GetComponent<GeoLockWrap>()) body.gameObject.AddComponent<GeoLockWrap>();
                if (def == XiSkills.BarrierBuff && !body.GetComponent<XiBarrierShell>()) body.gameObject.AddComponent<XiBarrierShell>();
            };
            CharacterBody.onBuffFinalStackLost += (body, def) =>
            {
                if (!body || def == null) return;
                if (def == GeoLockSkill.Buff) Object.Destroy(body.GetComponent<GeoLockWrap>());
                if (def == XiBarrierSkillGlue.Buff()) Object.Destroy(body.GetComponent<XiBarrierShell>());
            };
        }

        // The barrier-buff material, copied and set to an intense dark orange-yellow.
        public static Material XiBarrierMaterial()
        {
            var src = Plugin.Load<Material>("RoR2/Base/BarrierOnKill/matBarrier.mat");
            if (!src) return null;
            var m = new Material(src);
            var c = new Color(1f, 0.5f, 0.02f, 1f);
            foreach (var p in new[] { "_TintColor", "_Color", "_EmColor" })
                if (m.HasProperty(p)) m.SetColor(p, c * (p == "_EmColor" ? 2.5f : 1f));
            return m;
        }
    }

    // Every 0.2s, makes sure each body with the Geo-Lock / Xi Barrier buff has its visual and that bodies without it do not.
    // (Backs up the buff events, which are easy to miss.)
    public class BuffScanner : MonoBehaviour
    {
        float t;
        void Update()
        {
            t -= Time.unscaledDeltaTime;
            if (t > 0f) return;
            t = 0.2f;
            foreach (var body in CharacterBody.readOnlyInstancesList)
            {
                if (!body) continue;
                bool geo = GeoLockSkill.Buff != null && body.HasBuff(GeoLockSkill.Buff);
                var wrap = body.GetComponent<GeoLockWrap>();
                if (geo && !wrap) body.gameObject.AddComponent<GeoLockWrap>();
                else if (!geo && wrap) Destroy(wrap);

                bool xi = XiSkills.BarrierBuff != null && body.HasBuff(XiSkills.BarrierBuff);
                var shell = body.GetComponent<XiBarrierShell>();
                if (xi && !shell) { body.gameObject.AddComponent<XiBarrierShell>(); Plugin.Log.LogInfo("Xi barrier shell added"); }
                else if (!xi && shell) Destroy(shell);
            }
        }
    }

    static class XiBarrierSkillGlue { public static BuffDef Buff() => XiSkills.BarrierBuff; }

    // Wraps an enemy's model in the barrier material for as long as it is Geo-Locked.
    public class GeoLockWrap : MonoBehaviour
    {
        TemporaryOverlay overlay;
        void Start()
        {
            try
            {
                var body = GetComponent<CharacterBody>();
                var mt = body && body.modelLocator ? body.modelLocator.modelTransform : null;
                var model = mt ? mt.GetComponent<CharacterModel>() : null;
                var src = Plugin.Load<Material>("RoR2/Base/Common/matEnergyShield.mat") ?? Plugin.Load<Material>("RoR2/Base/BarrierOnKill/matBarrier.mat");
                if (!model || !src) return;
                var mat = new Material(src);
                var yellow = new Color(1f, 0.85f, 0.1f, 1f);
                foreach (var pr in new[] { "_TintColor", "_Color", "_EmColor", "_RimColor" })
                    if (mat.HasProperty(pr)) mat.SetColor(pr, yellow);
                overlay = gameObject.AddComponent<TemporaryOverlay>();
                overlay.duration = 60f;
                overlay.animateShaderAlpha = true;
                overlay.alphaCurve = AnimationCurve.Constant(0f, 1f, 1f);
                overlay.destroyComponentOnEnd = true;
                overlay.originalMaterial = mat;
                overlay.AddToCharacerModel(model);
            }
            catch (System.Exception e) { Plugin.Log.LogError("Geo-Lock wrap failed: " + e); }
        }
        void OnDestroy() { if (overlay) Destroy(overlay); }
    }

    // The Xi Barrier: a sphere parented to the Artificer herself, so it can never drift away from her.
    public class XiBarrierShell : MonoBehaviour
    {
        GameObject sphere;
        void Start()
        {
            var body = GetComponent<CharacterBody>();
            var src = Plugin.Load<GameObject>("RoR2/Base/Engi/EngiBubbleShield.prefab");
            Mesh mesh = null; Material[] mats = null; float meshR = 0f;
            if (src)
            {
                // Borrow only the bubble's mesh and materials and put them on our own object, so nothing else on the prefab can hide or move it.
                foreach (var mf in src.GetComponentsInChildren<MeshFilter>(true))
                {
                    var mr0 = mf.GetComponent<MeshRenderer>();
                    if (!mf.sharedMesh || !mr0) continue;
                    float rr = mf.sharedMesh.bounds.extents.x * Mathf.Abs(mf.transform.lossyScale.x);
                    if (rr > meshR) { meshR = rr; mesh = mf.sharedMesh; mats = mr0.sharedMaterials; }
                }
            }
            sphere = new GameObject("XiBarrierVisual");
            var filter = sphere.AddComponent<MeshFilter>();
            var rend = sphere.AddComponent<MeshRenderer>();
            rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            float r;
            if (mesh && mats != null && mats.Length > 0)
            {
                filter.sharedMesh = mesh;
                var copies = new Material[mats.Length];
                for (int i = 0; i < copies.Length; i++)
                {
                    copies[i] = mats[i] ? new Material(mats[i]) : null;
                    if (!copies[i]) continue;
                    foreach (var prop in new[] { "_TintColor", "_Color", "_EmColor" })
                        if (copies[i].HasProperty(prop)) copies[i].SetColor(prop, XiOrange(copies[i].GetColor(prop)));
                    XiColor.RemapTex(copies[i], XiOrange);
                    if (copies[i].HasProperty("_Cull")) copies[i].SetFloat("_Cull", 0f);          // visible from inside and outside
                    if (copies[i].HasProperty("_Boost")) copies[i].SetFloat("_Boost", Mathf.Max(2f, copies[i].GetFloat("_Boost")));
                    if (copies[i].HasProperty("_AlphaBoost")) copies[i].SetFloat("_AlphaBoost", Mathf.Max(1.5f, copies[i].GetFloat("_AlphaBoost")));
                    copies[i].renderQueue = 3100;
                }
                rend.sharedMaterials = copies;
                r = meshR;
            }
            else
            {
                filter.sharedMesh = GameObject.CreatePrimitive(PrimitiveType.Sphere).GetComponent<MeshFilter>().sharedMesh;
                var m = BuffVisuals.XiBarrierMaterial();
                if (m) rend.sharedMaterial = m;
                r = 0.5f;
            }
            sphere.transform.SetParent(transform, false);
            sphere.transform.position = body ? body.corePosition : transform.position;
            sphere.transform.localRotation = Quaternion.identity;
            float k = r > 0.05f ? XiSkills.BarrierRadius / r : XiSkills.BarrierRadius;
            sphere.transform.localScale = Vector3.one * k;
            Plugin.Log.LogInfo("Xi barrier shell built, measured radius " + r + ", scale " + k);
        }

        public static Color XiOrange(Color c)
        {
            return new Color(1f, 0.5f, 0.02f, c.a);
        }

        void FixedUpdate()
        {
            if (!NetworkServer.active) return;
            var body = GetComponent<CharacterBody>();
            if (!body) return;
            foreach (var c in Physics.OverlapSphere(body.corePosition, XiSkills.BarrierRadius, LayerIndex.projectile.mask, QueryTriggerInteraction.Collide))
            {
                var pc = c.GetComponentInParent<RoR2.Projectile.ProjectileController>();
                if (!pc) continue;
                var ptf = pc.GetComponent<TeamFilter>();
                if (ptf && ptf.teamIndex == body.teamComponent.teamIndex) continue;   // allied projectiles pass
                var fx = Plugin.Load<GameObject>("RoR2/DLC1/MajorAndMinorConstruct/OmniExplosionVFXMinorConstruct.prefab");   // the Xi Bolt's own impact
                if (fx) EffectManager.SpawnEffect(fx, new EffectData { origin = pc.transform.position, scale = 0.8f }, true);
                Destroy(pc.gameObject);
            }
        }

        void OnDestroy() { if (sphere) Destroy(sphere); }
    }
}
