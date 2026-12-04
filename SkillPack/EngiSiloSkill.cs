using EntityStates;
using RoR2;
using RoR2.Projectile;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SkillPack
{
    // Engineer special "Silo": a stationary purple-and-green missile rack that periodically fires Engineer harpoon rockets at enemies in range.
    public static class EngiSiloKit
    {
        const float Range = 45f, Interval = 1.3f, Life = 30f, Scale = 0.8f;
        const int Max = 2;
        static readonly Dictionary<GameObject, List<GameObject>> byOwner = new Dictionary<GameObject, List<GameObject>>();

        static Color PurpleGreen(Color c) => IconKit.Gradient3(c, new Color(0.12f, 0.03f, 0.2f), new Color(0.6f, 0.25f, 0.95f), new Color(0.45f, 1f, 0.35f));

        public static void Register()
        {
            var def = Kit.Reg("RoR2/Base/Engi/EngiBody.prefab", "special", "EngiSilo", "Silo",
                "Place a <style=cIsUtility>silo</style> in your skin colours that <style=cIsUtility>inherits all your items</style>. It cannot move and fires <style=cIsDamage>homing rockets</style> for <style=cIsDamage>200% damage</style> at enemies within 45m. Can place up to 2.",
                typeof(SiloState), 24f, "RoR2/Base/Engi/EngiBodyPlaceWalkerTurret.asset", "Weapon", false, true);
            Kit.Try("Silo icon", () =>
            {
                if (def == null) return;
                var own = EvaporateSkill.EmbeddedIcon("Silo.png");
                if (own) def.icon = own; else if (def.icon) def.icon = IconKit.Map(def.icon, PurpleGreen);
            });
            SkillOps.Add("silo", (o, a, b, f1, f2, t) => Plugin.Instance.StartCoroutine(Run(o, a, b)));
        }

        // The average colour of the Engineer's current skin (read from her body texture), so the silo matches it.
        static bool SkinColor(CharacterBody body, out Color avg)
        {
            avg = Color.white;
            try
            {
                var model = body && body.modelLocator ? body.modelLocator.modelTransform : null;
                var cm = model ? model.GetComponent<CharacterModel>() : null;
                Texture tex = null; Color tint = Color.white;
                if (cm && cm.baseRendererInfos != null)
                    foreach (var ri in cm.baseRendererInfos)
                    {
                        var m = ri.defaultMaterial;
                        if (m && m.mainTexture) { tex = m.mainTexture; if (m.HasProperty("_Color")) tint = m.GetColor("_Color"); break; }
                    }
                if (!tex) return false;
                var rt = RenderTexture.GetTemporary(8, 8, 0, RenderTextureFormat.ARGB32);
                Graphics.Blit(tex, rt);
                var prev = RenderTexture.active; RenderTexture.active = rt;
                var t2 = new Texture2D(8, 8, TextureFormat.RGBA32, false);
                t2.ReadPixels(new Rect(0, 0, 8, 8), 0, 0); t2.Apply();
                RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
                float r = 0, g = 0, b = 0; var px = t2.GetPixels();
                foreach (var p in px) { r += p.r; g += p.g; b += p.b; }
                avg = new Color(r / px.Length * tint.r, g / px.Length * tint.g, b / px.Length * tint.b, 1f);
                Object.Destroy(t2);
                return true;
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Silo skin colour: " + e.Message); return false; }
        }

        static GameObject Build(Vector3 pos, Vector3 fwd, CharacterBody owner)
        {
            System.Func<Color, Color> ramp = PurpleGreen;
            if (SkinColor(owner, out var skin))
            {
                Plugin.Log.LogInfo("Silo skin colour " + skin);
                var dark = skin * 0.3f; dark.a = 1f;
                var lite = Color.Lerp(skin, Color.white, 0.35f); lite.a = 1f;
                ramp = c => IconKit.Gradient3(c, dark, skin, lite);
            }
            GameObject go = null;
            try
            {
                var src = Plugin.Load<GameObject>("RoR2/Base/CommandMissile/PickupMissileRack.prefab") ?? Plugin.Load<GameObject>("RoR2/Base/CommandMissile/DisplayMissileRack.prefab");
                if (src)
                {
                    go = Object.Instantiate(src, pos, Quaternion.LookRotation(fwd));
                    foreach (var c in go.GetComponentsInChildren<Component>(true))
                        if (!(c is Transform) && !(c is Renderer) && !(c is MeshFilter) && !(c is ParticleSystem) && !(c is Light)) { try { Object.Destroy(c); } catch { } }
                    foreach (var l in go.GetComponentsInChildren<Light>(true)) Object.Destroy(l);
                    go.transform.localScale = Vector3.one * Scale;
                    go.transform.position = pos + Vector3.up * 0.55f;
                    XiColor.RecolorObject(go, ramp);
                }
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Silo model: " + e.Message); }
            if (!go) { go = GameObject.CreatePrimitive(PrimitiveType.Cylinder); go.transform.position = pos + Vector3.up * 1.5f; go.transform.localScale = new Vector3(1.2f, 1.5f, 1.2f); }
            return go;
        }

        static IEnumerator Run(GameObject owner, Vector3 point, Vector3 fwd)
        {
            var body = owner ? owner.GetComponent<CharacterBody>() : null;
            if (!body) yield break;
            fwd.y = 0f; if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            if (!byOwner.TryGetValue(owner, out var list)) byOwner[owner] = list = new List<GameObject>();
            list.RemoveAll(x => !x);
            while (list.Count >= Max) { var old = list[0]; list.RemoveAt(0); if (old) Object.Destroy(old); }
            var silo = Build(point, fwd, body);
            list.Add(silo);
            var rocket = Plugin.Load<GameObject>("RoR2/Base/Engi/EngiHarpoon.prefab");
            float t = 0f, next = 1f;
            while (t < Life && silo && body)
            {
                if (t >= next)
                {
                    Vector3 muzzle = silo.transform.position + Vector3.up * 1.1f;
                    HealthComponent best = null; float bd = Range;
                    foreach (var hc in Kit.Enemies(owner, muzzle, Range))
                    {
                        float d = Vector3.Distance(muzzle, hc.body.corePosition);
                        if (d < bd) { bd = d; best = hc; }
                    }
                    if (best && rocket)
                    {
                        next = t + Interval;
                        Vector3 dir = (best.body.corePosition - muzzle).normalized;
                        Vector3 up = Vector3.Slerp(Vector3.up, dir, 0.45f).normalized;   // leaves the silo upward, then homes in
                        ProjectileManager.instance.FireProjectile(rocket, muzzle, Util.QuaternionSafeLookRotation(up), owner, body.damage * 2f, 200f, body.RollCrit(),
                            DamageColorIndex.Default, best.body.gameObject, -1f);
                        Kit.Fx("RoR2/Base/Common/VFX/MuzzleflashMissile.prefab", muzzle, 1.2f);
                    }
                    else next = t + 0.25f;
                }
                t += 0.05f;
                yield return new WaitForSeconds(0.05f);
            }
            if (silo) { Kit.Fx("RoR2/Base/Common/VFX/OmniExplosionVFXQuick.prefab", silo.transform.position, 1.4f); Object.Destroy(silo); }
        }
    }

    public class SiloState : KState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            TryPlay(new[] { "Gesture, Additive", "Gesture, Override" }, new[] { "PlaceTurret", "PlaceBubbleShield" }, 0.4f);
            if (isAuthority)
            {
                var ray = GetAimRay();
                Vector3 p = Physics.Raycast(ray, out var h, 30f, LayerIndex.world.mask, QueryTriggerInteraction.Ignore) ? h.point : characterBody.footPosition + ray.direction * 8f;
                if (Physics.Raycast(p + Vector3.up * 3f, Vector3.down, out var g, 20f, LayerIndex.world.mask, QueryTriggerInteraction.Ignore)) p = g.point;
                Op("silo", p, ray.direction);
            }
        }
        public override void FixedUpdate() { base.FixedUpdate(); if (isAuthority && fixedAge >= 0.4f) outer.SetNextStateToMain(); }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Skill;
    }
}
