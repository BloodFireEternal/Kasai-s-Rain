using EntityStates;
using R2API;
using RoR2;
using RoR2.Projectile;
using RoR2.Skills;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Networking;

namespace SkillPack
{
    // Engineer primary alt: the stock grenade launcher, but the grenades stick, arm after 1 second and blow when an enemy is in range.
    public static class EngiStickyKit
    {
        public static SkillDef Def;
        public static GameObject Proj, Stock;
        const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;

        public static void Register()
        {
            var body = Plugin.Load<GameObject>("RoR2/Base/Engi/EngiBody.prefab");
            var stockDef = Plugin.Load<SkillDef>("RoR2/Base/Engi/EngiBodyFireGrenade.asset");
            var src = Plugin.Load<GameObject>("RoR2/Base/Engi/EngiGrenadeProjectile.prefab");
            if (!body || !stockDef || !src) { Plugin.Log.LogError("Sticky Grenades: Engi grenade assets not found."); return; }

            Proj = PrefabAPI.InstantiateClone(src, "EngiStickyGrenade", true);
            var ex = Proj.GetComponent<ProjectileImpactExplosion>();
            if (ex) Object.DestroyImmediate(ex);
            var simple = Proj.GetComponent<ProjectileSimple>();
            if (simple) simple.lifetime = 30f;
            var stick = Proj.GetComponent<ProjectileStickOnImpact>() ?? Proj.AddComponent<ProjectileStickOnImpact>();
            stick.ignoreWorld = false; stick.ignoreCharacters = false; stick.alignNormals = false; stick.attachToCharacter = true;
            Proj.AddComponent<StickyGrenadeBehaviour>();
            ContentAddition.AddProjectile(Proj);

            Def = Object.Instantiate(stockDef);
            ((Object)Def).name = "EngiStickyGrenades"; Def.skillName = "EngiStickyGrenades";
            Def.skillNameToken = "SKILLPACK_ENGISTICKY_NAME"; Def.skillDescriptionToken = "SKILLPACK_ENGISTICKY_DESC";
            LanguageAPI.Add(Def.skillNameToken, "Sticky Grenades");
            LanguageAPI.Add(Def.skillDescriptionToken, "Charge and fire grenades that <style=cIsUtility>stick</style> to what they hit. After <style=cIsUtility>1 second</style> they arm: an enemy already in range makes them detonate, otherwise their range shows and <style=cIsDamage>any enemy that enters it sets them off</style>. Only <style=cIsUtility>8</style> can be active: firing more detonates the oldest.");
            ContentAddition.AddSkillDef(Def);
            var loc = body.GetComponent<SkillLocator>();
            Plugin.AddVariant(body, loc.primary, Def);
            Kit.Defs["EngiStickyGrenades"] = Def;
            // the regular grenade icon, unchanged (Def is a clone of the stock def and already carries it)
            Kit.Try("Sticky icon", () => { var ic = Plugin.IconOf("RoR2/Base/Engi/EngiBodyFireGrenade.asset"); if (ic) Def.icon = ic; });

            // The stock firing state reads one shared projectile field; point it at the sticky one only for this skill.
            var fire = typeof(EntityStates.Engi.EngiWeapon.FireGrenades).GetMethod("FireGrenade", F);
            if (fire != null)
            {
                Stock = (GameObject)typeof(EntityStates.Engi.EngiWeapon.FireGrenades).GetField("projectilePrefab", F).GetValue(null);
                var h = new HarmonyLib.Harmony("com.bloodfireeternal.skillpack.stickygrenades");
                h.Patch(fire, prefix: new HarmonyLib.HarmonyMethod(typeof(EngiStickyKit).GetMethod(nameof(Prefix), System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)));
            }
            else Plugin.Log.LogWarning("Sticky Grenades: FireGrenade not found.");
        }

        static void Prefix(EntityStates.Engi.EngiWeapon.FireGrenades __instance)
        {
            try
            {
                var loc = __instance.outer ? __instance.outer.GetComponent<SkillLocator>() : null;
                bool sticky = loc && loc.primary && loc.primary.skillDef == Def;
                var fld = typeof(EntityStates.Engi.EngiWeapon.FireGrenades).GetField("projectilePrefab", F);
                if (Stock == null) Stock = (GameObject)fld.GetValue(null);
                fld.SetValue(null, sticky ? Proj : Stock);
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Sticky grenade swap: " + e.Message); }
        }
    }

    public class StickyGrenadeBehaviour : MonoBehaviour
    {
        const float Radius = 6f, ArmTime = 1f;
        bool stuck, armed; float stuckAt, armedAt, scan;
        ZoneVisual zone; GameObject field; Vector3 zonePos;
        ProjectileController pc; ProjectileDamage dmg; TeamFilter team;

        static readonly List<StickyGrenadeBehaviour> All = new List<StickyGrenadeBehaviour>();
        const int MaxActive = 8;

        void Start()
        {
            if (!NetworkServer.active) return;
            All.RemoveAll(x => !x);
            All.Add(this);
            // at most 8 per Engineer: the oldest goes off to make room for the new one
            var mine = All.FindAll(x => x && x.pc && pc && x.pc.owner == pc.owner);
            while (mine.Count > MaxActive) { var old = mine[0]; mine.RemoveAt(0); old.Explode(); }
        }

        void Awake()
        {
            pc = GetComponent<ProjectileController>(); dmg = GetComponent<ProjectileDamage>(); team = GetComponent<TeamFilter>();
            var st = GetComponent<ProjectileStickOnImpact>();
            if (st) st.stickEvent.AddListener(OnStuck);
        }

        void OnStuck()
        {
            if (stuck) return;
            stuck = true; stuckAt = Time.time;
            // settle quietly: no more physics, spinning or travelling, so it rides whatever it hit without wobbling
            var rb = GetComponent<Rigidbody>();
            if (rb) { rb.velocity = Vector3.zero; rb.angularVelocity = Vector3.zero; rb.useGravity = false; rb.interpolation = RigidbodyInterpolation.None; }
            foreach (var sp in GetComponents<ProjectileSimple>()) sp.enabled = false;
            foreach (var c in GetComponentsInChildren<Collider>()) if (!c.isTrigger) c.enabled = false;
        }

        List<HealthComponent> EnemiesIn()
        {
            var list = new List<HealthComponent>(); var seen = new HashSet<HealthComponent>();
            var ti = team ? team.teamIndex : TeamIndex.Player;
            foreach (var c in Physics.OverlapSphere(transform.position, Radius, LayerIndex.entityPrecise.mask, QueryTriggerInteraction.Collide))
            {
                var hb = c.GetComponent<HurtBox>(); var hc = hb ? hb.healthComponent : null;
                if (!hc || !hc.alive || !seen.Add(hc) || hc.body.teamComponent.teamIndex == ti) continue;
                list.Add(hc);
            }
            return list;
        }

        void Update()
        {
            if (!stuck) return;
            if (!armed && Time.time - stuckAt >= ArmTime)
            {
                armed = true; armedAt = Time.time;
                zonePos = transform.position;
                field = SpawnMineField(zonePos, Radius);
                if (!field) zone = new ZoneVisual(zonePos, Radius, new Color(1f, 0.8f, 0.2f));
            }
            if (!armed || !NetworkServer.active) return;
            scan -= Time.deltaTime;
            if (scan > 0f) return;
            scan = 0.1f;
            if (EnemiesIn().Count > 0) Explode();
        }

        void Explode()
        {
            var owner = pc ? pc.owner : null;
            var ob = owner ? owner.GetComponent<CharacterBody>() : null;
            new BlastAttack
            {
                attacker = owner, inflictor = gameObject, teamIndex = team ? team.teamIndex : TeamIndex.Player,
                position = transform.position, radius = Radius, baseDamage = dmg ? dmg.damage : 0f, baseForce = dmg ? dmg.force : 0f,
                crit = dmg && dmg.crit, falloffModel = BlastAttack.FalloffModel.None, procCoefficient = 1f,
                attackerFiltering = AttackerFiltering.NeverHitSelf, damageColorIndex = DamageColorIndex.Default
            }.Fire();
            Kit.Fx("RoR2/Base/Engi/EngiGrenadeExplosion.prefab", transform.position, Radius / 4f);
            Destroy(gameObject);
        }

        void OnDestroy() { All.Remove(this); if (zone != null) zone.Destroy(); if (field) Destroy(field); }

        // The Engineer mine's own proximity field: found by name inside the mine prefab and sized to the trigger radius.
        static GameObject SpawnMineField(Vector3 pos, float radius)
        {
            try
            {
                foreach (var key in new[] { "RoR2/Base/Engi/EngiMine.prefab", "RoR2/Base/Engi/EngiMineGhost.prefab" })
                {
                    var p = Plugin.Load<GameObject>(key);
                    if (!p) continue;
                    foreach (var t in p.GetComponentsInChildren<Transform>(true))
                    {
                        string n = t.name.ToLower();
                        if (t == p.transform || !(n.Contains("indicator") || n.Contains("area") || n.Contains("radius") || n.Contains("range") || n.Contains("proximity") || n.Contains("trigger"))) continue;
                        if (!t.GetComponentInChildren<Renderer>(true)) continue;
                        var go = Object.Instantiate(t.gameObject, pos, Quaternion.identity);
                        go.SetActive(true);
                        go.transform.localScale = t.lossyScale;
                        float ext = 0f; bool any = false; Bounds bb = default;
                        foreach (var r in go.GetComponentsInChildren<Renderer>(true)) { if (!any) { bb = r.bounds; any = true; } else bb.Encapsulate(r.bounds); }
                        if (any) ext = Mathf.Max(bb.extents.x, bb.extents.z);
                        if (ext > 0.01f) go.transform.localScale *= radius / ext;
                        Plugin.Log.LogInfo("Sticky grenade field: using " + key + " / " + t.name);
                        return go;
                    }
                }
                Plugin.Log.LogWarning("Sticky grenade field: no proximity indicator found in the mine prefab, using the generic zone.");
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Sticky grenade field: " + e.Message); }
            return null;
        }
    }
}
