using EntityStates;
using R2API;
using RoR2;
using RoR2.Projectile;
using RoR2.Skills;
using System.Collections.Generic;
using UnityEngine;

namespace SkillPack
{
    // Railgunner primaries: XQR Scatter Round System (charged homing volley) and XQR Smart Bolt System (weakpoint tagging bolt).
    public static class RailgunnerKit
    {
        const string Body = "RoR2/DLC1/Railgunner/RailgunnerBody.prefab";
        const string StockProj = "RoR2/DLC1/Railgunner/RailgunnerPistolProjectile.prefab";
        public static GameObject ScatterProj, BoltProj;

        static GameObject MakeHoming(string name, bool addMarker, float hue)
        {
            var src = Plugin.Load<GameObject>(StockProj);
            if (!src) return null;
            var p = PrefabAPI.InstantiateClone(src, name, true);
            if (!p.GetComponent<ProjectileTargetComponent>()) p.AddComponent<ProjectileTargetComponent>();
            var finder = p.GetComponent<ProjectileDirectionalTargetFinder>();
            if (!finder)
            {
                finder = p.AddComponent<ProjectileDirectionalTargetFinder>();
                finder.lookRange = 70f; finder.lookCone = 70f; finder.targetSearchInterval = 0.15f;
                finder.onlySearchIfNoTarget = true; finder.allowTargetLoss = false; finder.testLoS = false;
            }
            var steer = p.GetComponent<ProjectileSteerTowardTarget>();
            if (!steer) { steer = p.AddComponent<ProjectileSteerTowardTarget>(); steer.rotationSpeed = 300f; }
            else steer.rotationSpeed = Mathf.Max(steer.rotationSpeed, 300f);
            var simple = p.GetComponent<ProjectileSimple>();
            if (simple) { simple.lifetime = 4f; }
            var pc = p.GetComponent<ProjectileController>();
            if (pc && pc.ghostPrefab)
            {
                var g = PrefabAPI.InstantiateClone(pc.ghostPrefab, name + "Ghost", false);
                XiColor.RecolorObject(g, c => IconKit.Hue(c, hue, 1.2f));
                pc.ghostPrefab = g;
            }
            if (addMarker) p.AddComponent<SmartBoltMarker>();
            ContentAddition.AddProjectile(p);
            return p;
        }

        public static void Register()
        {
            ScatterProj = MakeHoming("XQRScatterRound", false, 0.07f);
            BoltProj = MakeHoming("XQRSmartBolt", true, 0.55f);
            const string icon = "RoR2/DLC1/Railgunner/RailgunnerBodyFirePistol.asset";
            var bolt = Kit.Reg(Body, "primary", "RailgunnerSmartBolt", "XQR Smart Bolt System",
                "Fire a homing bolt for <style=cIsDamage>120% damage</style>. Enemies it hits gain a visible <style=cIsDamage>weakpoint</style> - every one of your hits on them is a <style=cIsDamage>guaranteed critical strike</style> until they die.",
                typeof(SmartBoltState), 0.2f, icon, "Weapon", true, false);
            var scatter = Kit.Reg(Body, "primary", "RailgunnerScatterRound", "XQR Scatter Round System",
                "<style=cIsUtility>Hold</style> to charge up to <style=cIsDamage>16 homing shots</style> (<style=cIsUtility>0.25s</style> each, 4s for a full load). Release to blast <style=cIsDamage>every charged shot at once</style> for <style=cIsDamage>60% damage</style> each.",
                typeof(ScatterRoundState), 0.3f, icon, "Weapon", true, true);
            Kit.Try("Railgunner icons", () =>
            {
                var s = Plugin.IconOf(icon);
                if (!s) return;
                if (scatter != null) scatter.icon = IconKit.Map(s, c => IconKit.Hue(c, 0.07f, 1.7f));
                if (bolt != null) bolt.icon = IconKit.Map(s, c => IconKit.Hue(c, 0.58f, 1.3f));   // the same blue as the Marksman skills
                // cover-up: the game's own XQR Smart Rounds icon gets the red hue instead
                var stock = Plugin.Load<RoR2.Skills.SkillDef>(icon);
                if (stock) stock.icon = IconKit.Map(s, c => IconKit.Hue(c, 0.0f, 1.7f));
            });
            Kit.Try("Smart bolt hooks", SmartBoltMarker.Hook);
            Kit.Try("Solar skills", SolarKit.Register);
            Kit.Try("Railgunner passives", RailPassives.Register);
            var s0 = Kit.Reg(Body, "secondary", "RailgunnerS0Cannon", "S0 Cannon",
                "Fire a <style=cIsDamage>medium-range</style> piercing shot for <style=cIsDamage>700% damage</style>. Only <style=cIsDamage>critically strikes enemies at half health or less</style>. Cannot hit weakpoints.",
                typeof(S0CannonState), 5f, "RoR2/DLC1/Railgunner/RailgunnerBodyFireSnipeHeavy.asset", "Weapon", true, true);
            Kit.Try("S0 icon", () =>
            {
                var si = Plugin.IconOf("RoR2/DLC1/Railgunner/RailgunnerBodyFireSnipeHeavy.asset");
                if (si && s0 != null) s0.icon = IconKit.Map(si, c => IconKit.Hue(c, 0.06f, 1.9f));
            });
        }
    }

    public class SmartBoltMarker : MonoBehaviour
    {
        public static void Hook()
        {
            GlobalEventManager.onServerDamageDealt += report =>
            {
                try
                {
                    var di = report.damageInfo;
                    if (di == null || !di.inflictor || !di.inflictor.GetComponent<SmartBoltMarker>()) return;
                    var vb = report.victimBody;
                    if (!vb || !vb.healthComponent || !vb.healthComponent.alive) return;
                    var wp = vb.GetComponent<SmartWeakpoint>();
                    if (!wp) wp = vb.gameObject.AddComponent<SmartWeakpoint>();
                    wp.Attach(di.attacker, di.position);
                }
                catch (System.Exception e) { Plugin.Log.LogWarning("Smart bolt attach: " + e.Message); }
            };
            var h = new HarmonyLib.Harmony("com.bloodfireeternal.skillpack.smartbolt");
            var m = typeof(HealthComponent).GetMethod("TakeDamage", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            if (m != null) h.Patch(m, prefix: new HarmonyLib.HarmonyMethod(typeof(SmartBoltMarker).GetMethod(nameof(Prefix), System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)));
            else Plugin.Log.LogWarning("Smart bolt: TakeDamage not found.");
        }

        static void Prefix(HealthComponent __instance, DamageInfo damageInfo)
        {
            if (damageInfo == null || !damageInfo.attacker || !__instance || !__instance.body) return;
            var wp = __instance.body.GetComponent<SmartWeakpoint>();
            if (wp && wp.Owner == damageInfo.attacker) damageInfo.crit = true;
        }
    }

    // Lives on a tagged enemy; the glowing mark sits where the bolt landed and follows the enemy.
    public class SmartWeakpoint : MonoBehaviour
    {
        public GameObject Owner;
        GameObject mark; Transform ring;

        public void Attach(GameObject owner, Vector3 worldPos)
        {
            Owner = owner;
            if (mark) Destroy(mark);
            var body = GetComponent<CharacterBody>();
            var root = body && body.coreTransform ? body.coreTransform : transform;
            mark = new GameObject("SmartWeakpoint");
            mark.transform.SetParent(root, false);
            mark.transform.position = worldPos == Vector3.zero ? root.position : worldPos;
            var mat0 = Plugin.Load<Material>("RoR2/Base/Common/VFX/matCritImpact.mat");
            Material mat = null;
            if (mat0)
            {
                mat = new Material(mat0);
                foreach (var pr in new[] { "_TintColor", "_Color", "_EmColor" }) if (mat.HasProperty(pr)) mat.SetColor(pr, new Color(0.35f, 0.85f, 1f, mat.GetColor(pr).a));
            }
            var dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(dot.GetComponent<Collider>());
            dot.transform.SetParent(mark.transform, false);
            dot.transform.localScale = Vector3.one * 0.35f;
            var ringObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(ringObj.GetComponent<Collider>());
            ringObj.transform.SetParent(mark.transform, false);
            ringObj.transform.localScale = Vector3.one * 0.7f;
            ring = ringObj.transform;
            foreach (var r in mark.GetComponentsInChildren<Renderer>())
            {
                if (mat) r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            var l = mark.AddComponent<Light>();
            l.color = new Color(0.35f, 0.85f, 1f); l.range = 5f; l.intensity = 2f;
        }

        void Update()
        {
            if (ring) ring.localScale = Vector3.one * (0.55f + 0.2f * Mathf.Sin(Time.time * 8f));
        }

        void OnDestroy() { if (mark) Destroy(mark); }
    }

    public class SmartBoltState : KState
    {
        float dur; bool fired0;
        public override void OnEnter()
        {
            base.OnEnter();
            dur = 0.45f / Mathf.Max(0.5f, attackSpeedStat);
            StartAimMode(1.5f, false);
            PlayEsc("RoR2/DLC1/Railgunner/EntityStates.Railgunner.Weapon.FirePistol.asset", "FirePistol", dur);
            if (isAuthority && RailgunnerKit.BoltProj)
            {
                var r = GetAimRay();
                ProjectileManager.instance.FireProjectile(RailgunnerKit.BoltProj, r.origin, Util.QuaternionSafeLookRotation(r.direction), gameObject, damageStat * 1.2f, 300f, RollCrit());
                fired0 = true;
            }
        }
        public override void FixedUpdate()
        {
            base.FixedUpdate();
            if (isAuthority && fixedAge >= dur) outer.SetNextStateToMain();
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Skill;
    }

    public class ScatterRoundState : KState
    {
        const int Max = 16; const float Per = 0.25f;
        int shots; bool released; float fireTime;
        ScatterAmmoHud hud;
        public override void OnEnter() { base.OnEnter(); StartAimMode(5f, false); if (isAuthority) hud = ScatterAmmoHud.Create(Max); }
        public override void OnExit() { if (hud) hud.Kill(); base.OnExit(); }
        public override void FixedUpdate()
        {
            base.FixedUpdate();
            if (!isAuthority) return;
            if (hud) hud.Set(shots);
            if (!released)
            {
                StartAimMode(1f, false);
                shots = Mathf.Min(Max, Mathf.FloorToInt(fixedAge / Per));
                if (characterBody) characterBody.SetSpreadBloom(shots / (float)Max, false);
                if (!inputBank || !inputBank.skill1.down)
                {
                    released = true; fireTime = fixedAge;
                    Fire(Mathf.Max(1, shots));
                }
            }
            else if (fixedAge >= fireTime + 0.3f) outer.SetNextStateToMain();
        }
        void Fire(int n)
        {
            PlayEsc("RoR2/DLC1/Railgunner/EntityStates.Railgunner.Weapon.FirePistol.asset", "FirePistol", 0.3f);
            if (!RailgunnerKit.ScatterProj) return;
            var r = GetAimRay();
            bool crit = RollCrit();
            for (int i = 0; i < n; i++)
            {
                Vector3 d = Util.ApplySpread(r.direction, 0f, 4f + n * 0.5f, 1f, 1f, 0f, 0f);
                ProjectileManager.instance.FireProjectile(RailgunnerKit.ScatterProj, r.origin, Util.QuaternionSafeLookRotation(d), gameObject, damageStat * 0.6f, 100f, crit);
            }
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.PrioritySkill;
    }
}

namespace SkillPack
{
    public class SolarSkillDef : SkillDef
    {
        public override bool CanExecute(GenericSkill skillSlot) => base.CanExecute(skillSlot) && Charge(skillSlot) >= 100;
        public override bool IsReady(GenericSkill skillSlot) => base.IsReady(skillSlot) && Charge(skillSlot) >= 100;
        static int Charge(GenericSkill s) => s && s.characterBody && SolarKit.ChargeBuff ? s.characterBody.GetBuffCount(SolarKit.ChargeBuff) : 0;
    }

    // Railgunner: Solarcharge (special, charged by primary hits) and Solar Field Device (utility zone).
    public static class SolarKit
    {
        const string Body = "RoR2/DLC1/Railgunner/RailgunnerBody.prefab";
        public static BuffDef ChargeBuff, BoostBuff;
        public static SkillDef SolarDef;
        public static GameObject Tracer, S0Tracer;

        // Forces every particle, trail, line and light of an effect to one colour (the stock tints only partly follow a recolour).
        public static void ForceColor(GameObject go, Color c)
        {
            foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true)) { var m = ps.main; m.startColor = c; }
            foreach (var tr in go.GetComponentsInChildren<TrailRenderer>(true)) { tr.startColor = c; tr.endColor = new Color(c.r, c.g, c.b, 0f); }
            foreach (var lr in go.GetComponentsInChildren<LineRenderer>(true)) { lr.startColor = c; lr.endColor = c; }
            foreach (var l in go.GetComponentsInChildren<Light>(true)) l.color = c;
        }
        static readonly Color Orange = new Color(1f, 0.5f, 0.1f);

        public static void Register()
        {
            ChargeBuff = Kit.NewBuff("SkillPackSolarCharge", Orange, false, true);
            BoostBuff = Kit.NewBuff("SkillPackSolarBoost", Orange, false, false);
            RecalculateStatsAPI.GetStatCoefficients += (body, args) =>
            {
                if (body && BoostBuff && body.HasBuff(BoostBuff)) { args.moveSpeedMultAdd += 0.1f; args.attackSpeedMultAdd += 0.1f; }
            };

            var body0 = Plugin.Load<GameObject>(Body);
            var loc = body0 ? body0.GetComponent<SkillLocator>() : null;
            if (loc && loc.special)
            {
                var def = ScriptableObject.CreateInstance<SolarSkillDef>();
                def.skillName = "RailgunnerSolarcharge";
                def.skillNameToken = "SKILLPACK_RAILGUNNERSOLARCHARGE_NAME";
                def.skillDescriptionToken = "SKILLPACK_RAILGUNNERSOLARCHARGE_DESC";
                LanguageAPI.Add(def.skillNameToken, "Solarcharge");
                LanguageAPI.Add(def.skillDescriptionToken, "<style=cIsDamage>Primary attacks</style> that hit enemies charge this skill. Shown as a <style=cIsUtility>percentage</style>. At <style=cIsDamage>100%</style>, <style=cIsUtility>hold</style> to charge for 1.4s, then fire a <style=cIsDamage>piercing blazing solar beam for 2500% damage</style>.");
                def.activationState = new EntityStates.SerializableEntityStateType(typeof(SolarShotState));
                def.activationStateMachineName = "Weapon";
                def.baseRechargeInterval = 0f; def.baseMaxStock = 1; def.rechargeStock = 1; def.requiredStock = 1; def.stockToConsume = 1;
                def.isCombatSkill = true; def.mustKeyPress = true; def.interruptPriority = EntityStates.InterruptPriority.Skill;
                ContentAddition.AddSkillDef(def);
                ContentAddition.AddEntityState(typeof(SolarShotState), out _);
                Plugin.AddVariant(body0, loc.special, def);
                Kit.Defs[def.skillName] = def; SolarDef = def;
            }
            var field = Kit.Reg(Body, "utility", "RailgunnerSolarField", "Solar Field Device",
                "Deploy a <style=cIsDamage>solar field</style>. Allies inside gain <style=cIsUtility>10% attack speed and movement speed</style>; enemies inside take <style=cIsDamage>constant damage</style>.",
                typeof(SolarFieldState), 14f, "RoR2/DLC1/Railgunner/RailgunnerBodyFireMineConcussive.asset", "Weapon", false, true);

            Kit.Try("Solar icons", () =>
            {
                var sp = Plugin.IconOf("RoR2/DLC1/Railgunner/RailgunnerBodyChargeSnipeSuper.asset") ?? Plugin.IconOf("RoR2/DLC1/Railgunner/Skills.Railgunner.SpecialAlt1.asset");
                if (sp && SolarDef != null) SolarDef.icon = IconKit.Map(sp, c => IconKit.Hue(c, 0.04f, 1.7f));
                var ut = Plugin.IconOf("RoR2/DLC1/Railgunner/RailgunnerBodyFireMineConcussive.asset");
                if (ut && field != null) field.icon = IconKit.Map(ut, c => IconKit.Hue(c, 0.07f, 1.4f));
            });
            Kit.Try("Solar tracer", () =>
            {
                var trc = Plugin.Load<GameObject>("RoR2/DLC1/Railgunner/TracerRailgunSuper.prefab");
                if (!trc) return;
                Tracer = PrefabAPI.InstantiateClone(trc, "SolarBeamTracer", false);
                XiColor.RecolorObject(Tracer, c => IconKit.Hue(c, 0.03f, 1.8f));
                ForceColor(Tracer, new Color(1f, 0.28f, 0.04f));
                if (Tracer.GetComponent<EffectComponent>()) ContentAddition.AddEffect(Tracer);
                var t2 = Plugin.Load<GameObject>("RoR2/DLC1/Railgunner/TracerRailgunLight.prefab");
                if (t2)
                {
                    S0Tracer = PrefabAPI.InstantiateClone(t2, "S0CannonTracer", false);
                    XiColor.RecolorObject(S0Tracer, c => IconKit.Hue(c, 0.04f, 1.8f));
                    ForceColor(S0Tracer, new Color(1f, 0.33f, 0.05f));
                    if (S0Tracer.GetComponent<EffectComponent>()) ContentAddition.AddEffect(S0Tracer); else S0Tracer = null;
                }
            });

            // Primary hits charge the special.
            GlobalEventManager.onServerDamageDealt += report =>
            {
                try
                {
                    var ab = report.attackerBody; var di = report.damageInfo;
                    if (!ab || di == null || !di.inflictor || SolarDef == null) return;
                    var l = ab.skillLocator;
                    if (!l || !l.special || l.special.skillDef != SolarDef) return;
                    string n = di.inflictor.name;
                    if (!(n.Contains("RailgunnerPistolProjectile") || n.Contains("XQR"))) return;
                    int cur = ab.GetBuffCount(ChargeBuff);
                    if (cur < 100) ab.SetBuffCount(ChargeBuff.buffIndex, Mathf.Min(100, cur + 3));
                }
                catch (System.Exception e) { Plugin.Log.LogWarning("Solarcharge: " + e.Message); }
            };

            // Show the charge percentage in place of the cooldown timer.
            Kit.Try("Solar HUD", () =>
            {
                var h = new HarmonyLib.Harmony("com.bloodfireeternal.skillpack.solarhud");
                var m = typeof(RoR2.UI.SkillIcon).GetMethod("LateUpdate", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                if (m != null) h.Patch(m, postfix: new HarmonyLib.HarmonyMethod(typeof(SolarKit).GetMethod(nameof(IconPostfix), System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)));
                else Plugin.Log.LogWarning("Solarcharge: SkillIcon.LateUpdate not found.");
            });

            SkillOps.Add("solarspend", (o, a, b, f1, f2, t) =>
            {
                var bd = o ? o.GetComponent<CharacterBody>() : null;
                if (bd && ChargeBuff) bd.SetBuffCount(ChargeBuff.buffIndex, 0);
            });
            SkillOps.Add("solarfield", (o, a, b, f1, f2, t) => Plugin.Instance.StartCoroutine(Field(o, a)));
        }

        static void IconPostfix(RoR2.UI.SkillIcon __instance)
        {
            var ts = __instance.targetSkill;
            if (ts == null || ts.skillDef != SolarDef || !ts.characterBody) return;
            int pct = ts.characterBody.GetBuffCount(ChargeBuff);
            if (__instance.cooldownText) __instance.cooldownText.gameObject.SetActive(false);
            if (__instance.stockText) { __instance.stockText.gameObject.SetActive(true); __instance.stockText.text = pct + "%"; }
        }

        static System.Collections.IEnumerator Field(GameObject owner, Vector3 c)
        {
            const float R = 14f;
            var ob = owner ? owner.GetComponent<CharacterBody>() : null;
            var team = ob && ob.teamComponent ? ob.teamComponent.teamIndex : TeamIndex.Player;
            var zone = new ZoneVisual(c, R, new Color(1f, 0.42f, 0.08f));
            zone.SetFade(0f);
            // Polar-style field: the stock Polar Field Device sphere material, shifted to orange.
            GameObject orb = null;
            var orbBase = new Dictionary<string, Color>();
            try
            {
                var mat = Plugin.Load<Material>("RoR2/DLC1/Railgunner/matRailgunSphere.mat") ?? Plugin.Load<Material>("RoR2/DLC1/Railgunner/matRailgunLightSphere.mat");
                orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Object.Destroy(orb.GetComponent<Collider>());
                orb.transform.position = c + Vector3.up * 1f;
                orb.transform.localScale = Vector3.one * R * 2f;
                var rd = orb.GetComponent<Renderer>();
                rd.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (mat) { rd.sharedMaterial = new Material(mat); XiColor.RecolorObject(orb, x => IconKit.Hue(x, 0.07f, 0.9f)); }
                else { rd.material.color = new Color(1f, 0.5f, 0.1f, 0.2f); }
                foreach (var p in new[] { "_TintColor", "_Color", "_EmColor" })
                    if (rd.sharedMaterial.HasProperty(p)) { var oc = rd.sharedMaterial.GetColor(p); orbBase[p] = new Color(oc.r * 0.5f, oc.g * 0.5f, oc.b * 0.5f, oc.a * 0.45f); }
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Solar orb: " + e.Message); }
            float t = 0f, tick = 0f;
            const float Life = 12f, FadeIn = 1f, FadeOut = 1.4f;
            while (t < Life)
            {
                // smooth fade in and out
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Min(t / FadeIn, (Life - t) / FadeOut));
                zone.SetFade(k);
                if (orb && orb.GetComponent<Renderer>().sharedMaterial is Material om)
                    foreach (var kv in orbBase) if (om.HasProperty(kv.Key)) om.SetColor(kv.Key, new Color(kv.Value.r * k, kv.Value.g * k, kv.Value.b * k, kv.Value.a * k));
                tick -= 0.05f;
                if (tick <= 0f)
                {
                    tick = 0.25f;
                    foreach (var b in new List<CharacterBody>(CharacterBody.readOnlyInstancesList))
                        if (b && b.teamComponent && b.teamComponent.teamIndex == team && Vector3.Distance(b.corePosition, c) <= R)
                            b.AddTimedBuff(BoostBuff, 0.6f);
                    if (ob)
                        foreach (var hc in Kit.Enemies(owner, c, R))
                            Kit.Hit(hc, owner, ob.damage * 0.6f, Vector3.zero, DamageType.Generic, 0.2f);
                }
                t += 0.05f;
                yield return new WaitForSeconds(0.05f);
            }
            zone.Destroy();
            if (orb) Object.Destroy(orb);
        }
    }

    public class SolarFieldState : KState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            TryPlay(new[] { "Gesture, Additive", "Gesture, Override" }, new[] { "FireMineConcussive", "FirePistol" }, 0.4f);
            if (isAuthority)
            {
                var ray = GetAimRay();
                Vector3 c = Physics.Raycast(ray, out var h, 35f, LayerIndex.world.mask) ? h.point : characterBody.footPosition + ray.direction * 12f;
                Op("solarfield", c, Vector3.zero);
            }
        }
        public override void FixedUpdate() { base.FixedUpdate(); if (isAuthority && fixedAge >= 0.4f) outer.SetNextStateToMain(); }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Skill;
    }

    public class SolarShotState : KState
    {
        const float ChargeTime = 1.4f;
        bool fired; float fireTime; GameObject orb;
        public override void OnEnter()
        {
            base.OnEnter();
            StartAimMode(2f, false);
            try
            {
                var mat = Plugin.Load<Material>("RoR2/DLC1/Railgunner/matRailgunSphere.mat");
                orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Object.Destroy(orb.GetComponent<Collider>());
                var rd = orb.GetComponent<Renderer>(); rd.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (mat) { rd.sharedMaterial = new Material(mat); XiColor.RecolorObject(orb, x => IconKit.Hue(x, 0.03f, 1.8f)); }
                else rd.material.color = new Color(1f, 0.3f, 0.05f, 0.8f);
                var l = orb.AddComponent<Light>(); l.color = new Color(1f, 0.3f, 0.05f); l.range = 6f; l.intensity = 0f;
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Solar charge fx: " + e.Message); }
        }
        public override void OnExit() { if (orb) Destroy(orb); base.OnExit(); }
        public override void FixedUpdate()
        {
            base.FixedUpdate();
            if (!fired)
            {
                float k = Mathf.Clamp01(fixedAge / ChargeTime);
                StartAimMode(0.5f, false);
                if (orb)
                {
                    var r0 = GetAimRay();
                    orb.transform.position = r0.origin + r0.direction * 1.4f + Vector3.down * 0.15f;
                    orb.transform.localScale = Vector3.one * Mathf.Lerp(0.1f, 1.2f, k) * (1f + 0.08f * Mathf.Sin(fixedAge * 40f));
                    var l = orb.GetComponent<Light>(); if (l) l.intensity = Mathf.Lerp(0.2f, 4f, k);
                }
                if (characterBody) characterBody.SetSpreadBloom(1f - k, false);
                if (!isAuthority) return;
                if (inputBank && !inputBank.skill4.down && k < 1f) { outer.SetNextStateToMain(); return; }   // let go early: nothing spent
                if (k >= 1f) Fire();
            }
            else if (isAuthority && fixedAge >= fireTime + 0.5f) outer.SetNextStateToMain();
        }
        void Fire()
        {
            fired = true; fireTime = fixedAge;
            if (orb) Destroy(orb);
            PlayEsc("RoR2/DLC1/Railgunner/EntityStates.Railgunner.Weapon.FirePistol.asset", "FirePistol", 0.5f);
            var r = GetAimRay();
            new BulletAttack
            {
                owner = gameObject, weapon = gameObject, origin = r.origin, aimVector = r.direction,
                damage = damageStat * 25f, force = 3000f, procCoefficient = 1f, maxDistance = 1000f, radius = 0.6f, isCrit = RollCrit(),
                stopperMask = LayerIndex.world.mask, hitMask = LayerIndex.entityPrecise.mask | LayerIndex.world.mask,
                tracerEffectPrefab = SolarKit.Tracer ?? Plugin.Load<GameObject>("RoR2/DLC1/Railgunner/TracerRailgunSuper.prefab"),
                hitEffectPrefab = Plugin.Load<GameObject>("RoR2/DLC1/Railgunner/ImpactRailgun.prefab"),
                falloffModel = BulletAttack.FalloffModel.None
            }.Fire();
            Op("solarspend", Vector3.zero, Vector3.zero);
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.PrioritySkill;
    }
}

namespace SkillPack
{
    public class S0CannonState : KState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            StartAimMode(2f, false);
            PlayEsc("RoR2/DLC1/Railgunner/EntityStates.Railgunner.Weapon.FirePistol.asset", "FirePistol", 0.5f);
            if (!isAuthority) return;
            var r = GetAimRay();
            bool roll = RollCrit();
            var ba = new BulletAttack
            {
                owner = gameObject, weapon = gameObject, origin = r.origin, aimVector = r.direction,
                damage = damageStat * 7f, force = 1800f, procCoefficient = 1f, maxDistance = 70f, radius = 0.4f, isCrit = false,
                stopperMask = LayerIndex.world.mask, hitMask = LayerIndex.entityPrecise.mask | LayerIndex.world.mask,
                falloffModel = BulletAttack.FalloffModel.None,
                tracerEffectPrefab = SolarKit.S0Tracer ?? Plugin.Load<GameObject>("RoR2/DLC1/Railgunner/TracerRailgunLight.prefab"),
                hitEffectPrefab = Plugin.Load<GameObject>("RoR2/DLC1/Railgunner/ImpactRailgunLight.prefab")
            };
            ba.hitCallback = (BulletAttack b, ref BulletAttack.BulletHit hit) =>
            {
                var hb = hit.hitHurtBox;
                var hc = hb ? hb.healthComponent : null;
                b.isCrit = hc && hc.combinedHealthFraction <= 0.5f;   // guaranteed crit on enemies at half health or less
                return BulletAttack.defaultHitCallback(b, ref hit);
            };
            ba.Fire();
        }
        public override void FixedUpdate() { base.FixedUpdate(); if (isAuthority && fixedAge >= 0.5f) outer.SetNextStateToMain(); }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.PrioritySkill;
    }
}

namespace SkillPack
{
    // Railgunner passives: Photon Accelerator (crit chance -> attack speed) and Pressure Condenser (weakpoints explode instead of critting).
    public static class RailPassives
    {
        public static SkillDef Photon, Condenser;
        const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;

        static SkillDef Mk(string name, string title, string desc, Sprite icon)
        {
            var d = ScriptableObject.CreateInstance<SkillDef>();
            d.skillName = name;
            d.skillNameToken = "SKILLPACK_" + name.ToUpper() + "_NAME";
            d.skillDescriptionToken = "SKILLPACK_" + name.ToUpper() + "_DESC";
            LanguageAPI.Add(d.skillNameToken, title);
            LanguageAPI.Add(d.skillDescriptionToken, desc);
            d.activationState = new EntityStates.SerializableEntityStateType(typeof(EntityStates.Idle));
            d.activationStateMachineName = "Weapon";
            d.baseMaxStock = 0; d.baseRechargeInterval = 0f; d.isCombatSkill = false;
            d.icon = icon;
            ContentAddition.AddSkillDef(d);
            Kit.Defs[name] = d;
            return d;
        }

        public static void Register()
        {
            var body = Plugin.Load<GameObject>("RoR2/DLC1/Railgunner/RailgunnerBody.prefab");
            if (!body) return;
            var stock = Plugin.IconOf("RoR2/DLC1/Railgunner/RailgunnerBodyPassiveConvertCrit.asset");
            Sprite orange = null, blue = null;
            Kit.Try("passive icons", () =>
            {
                if (!stock) return;
                orange = IconKit.Map(stock, c => IconKit.Hue(c, 0.07f, 1.5f));
                blue = IconKit.Map(stock, c => IconKit.Hue(c, 0.55f, 1.3f));
            });
            Photon = Mk("RailgunnerPhotonAccelerator", "Photon Accelerator",
                "<style=cIsDamage>Critical chance</style> is converted into <style=cIsUtility>attack speed</style>. You no longer critically strike.", orange);
            Condenser = Mk("RailgunnerPressureCondenser", "Pressure Condenser",
                "Weakpoints no longer critically strike, but <style=cIsDamage>explode for a weak area of damage</style> (a critical strike makes it 20% larger and barely stronger). <style=cIsDamage>Critical strikes work normally</style> for all attacks.", blue);

            GenericSkill gs = null;
            foreach (var g in body.GetComponents<GenericSkill>())
                if (g.skillFamily && ((Object)g.skillFamily).name.Contains("Passive")) gs = g;
            if (gs != null) { Plugin.AddVariant(body, gs, Condenser); Plugin.AddVariant(body, gs, Photon); }
            else
            {
                var fam = ScriptableObject.CreateInstance<SkillFamily>();
                ((Object)fam).name = "RailgunnerPassiveFamilyKR";
                var stockDef = Plugin.Load<SkillDef>("RoR2/DLC1/Railgunner/RailgunnerBodyPassiveConvertCrit.asset");
                var list = new List<SkillFamily.Variant>();
                if (stockDef) list.Add(new SkillFamily.Variant { skillDef = stockDef, viewableNode = new ViewablesCatalog.Node(stockDef.skillNameToken, false, null) });
                list.Add(new SkillFamily.Variant { skillDef = Condenser, viewableNode = new ViewablesCatalog.Node(Condenser.skillNameToken, false, null) });
                list.Add(new SkillFamily.Variant { skillDef = Photon, viewableNode = new ViewablesCatalog.Node(Photon.skillNameToken, false, null) });
                fam.variants = list.ToArray();
                ContentAddition.AddSkillFamily(fam);
                gs = body.AddComponent<GenericSkill>();
                gs.skillName = "RailgunnerPassiveKR";
                LanguageAPI.Add("SKILLPACK_RAILPASSIVE_TITLE", "Passive");
                gs.loadoutTitleToken = "SKILLPACK_RAILPASSIVE_TITLE";
                typeof(GenericSkill).GetField("_skillFamily", F).SetValue(gs, fam);
            }

            var h = new HarmonyLib.Harmony("com.bloodfireeternal.skillpack.railpassives");
            var rs = typeof(CharacterBody).GetMethod("RecalculateStats", F);
            if (rs != null) h.Patch(rs, postfix: new HarmonyLib.HarmonyMethod(typeof(RailPassives).GetMethod(nameof(StatsPostfix), System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)));
            var td = typeof(HealthComponent).GetMethod("TakeDamage", F);
            if (td != null) h.Patch(td, prefix: new HarmonyLib.HarmonyMethod(typeof(RailPassives).GetMethod(nameof(DamagePrefix), System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)));
        }

        static bool Has(CharacterBody b, SkillDef def)
        {
            if (!b || def == null) return false;
            foreach (var g in b.GetComponents<GenericSkill>()) if (g.skillDef == def) return true;
            return false;
        }

        static void SetProp(object o, string n, float v)
        {
            var m = o.GetType().GetProperty(n, F)?.GetSetMethod(true);
            if (m != null) m.Invoke(o, new object[] { v });
        }

        // Crit chance as it would be without the Railgunner's own crit handling.
        static float RawCrit(CharacterBody b)
        {
            float c = b.baseCrit + b.levelCrit * (b.level - 1f);
            if (b.inventory) c += 10f * b.inventory.GetItemCount(RoR2Content.Items.CritGlasses);
            return Mathf.Max(b.crit, c);
        }

        static void StatsPostfix(CharacterBody __instance)
        {
            try
            {
                var b = __instance;
                if (!b || b.bodyIndex != BodyCatalog.FindBodyIndex("RailgunnerBody")) return;
                if (Has(b, Photon))
                {
                    float c = RawCrit(b);
                    SetProp(b, "attackSpeed", b.attackSpeed * (1f + c * 0.01f));
                    SetProp(b, "crit", 0f);
                }
                else if (Has(b, Condenser)) SetProp(b, "crit", RawCrit(b));
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Rail passive stats: " + e.Message); }
        }

        static void DamagePrefix(HealthComponent __instance, DamageInfo damageInfo)
        {
            try
            {
                if (damageInfo == null || !damageInfo.attacker) return;
                DamageTypeCombo combo = damageInfo.damageType;
                if ((combo.damageType & DamageType.WeakPointHit) == 0) return;
                var ab = damageInfo.attacker.GetComponent<CharacterBody>();
                if (!ab || !Has(ab, Condenser)) return;
                combo.damageType &= ~DamageType.WeakPointHit;
                damageInfo.damageType = combo;
                damageInfo.crit = ab.RollCrit();
                if (NetworkServerActive())
                {
                    new BlastAttack
                    {
                        attacker = damageInfo.attacker, inflictor = damageInfo.attacker, teamIndex = ab.teamComponent.teamIndex,
                        position = damageInfo.position, radius = damageInfo.crit ? 8.4f : 7f, baseDamage = damageInfo.damage * 0.35f * (damageInfo.crit ? 1.05f : 1f), baseForce = 0f, crit = false,
                        falloffModel = BlastAttack.FalloffModel.None, procCoefficient = 0f, attackerFiltering = AttackerFiltering.NeverHitSelf,
                        damageColorIndex = DamageColorIndex.Default
                    }.Fire();
                    Kit.Fx("RoR2/DLC1/Railgunner/ImpactRailgun.prefab", damageInfo.position, damageInfo.crit ? 1.92f : 1.6f);
                }
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Pressure Condenser: " + e.Message); }
        }

        static bool NetworkServerActive() => UnityEngine.Networking.NetworkServer.active;
    }
}

namespace SkillPack
{
    // Ammo divits either side of the reticle: one per charged Scatter Round shot (8 per side).
    public class ScatterAmmoHud : MonoBehaviour
    {
        UnityEngine.UI.Image[] ticks;
        int shown = -1;
        static readonly Color On = new Color(1f, 0.6f, 0.12f, 0.95f), Off = new Color(1f, 1f, 1f, 0.22f);

        public static ScatterAmmoHud Create(int n)
        {
            var go = new GameObject("ScatterAmmoHud");
            var cv = go.AddComponent<Canvas>();
            cv.renderMode = RenderMode.ScreenSpaceOverlay; cv.sortingOrder = 50;
            var hud = go.AddComponent<ScatterAmmoHud>();
            hud.ticks = new UnityEngine.UI.Image[n];
            for (int i = 0; i < n; i++)
            {
                int side = i % 2 == 0 ? -1 : 1, idx = i / 2;   // alternate sides, filling outward from the reticle
                var t = new GameObject("tick" + i);
                t.transform.SetParent(go.transform, false);
                var img = t.AddComponent<UnityEngine.UI.Image>();
                var rt = img.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(4f, 20f);
                rt.anchoredPosition = new Vector2(side * (46f + idx * 9f), 0f);
                img.color = Off;
                hud.ticks[i] = img;
            }
            return hud;
        }

        public void Set(int n)
        {
            if (n == shown) return;
            shown = n;
            for (int i = 0; i < ticks.Length; i++) ticks[i].color = i < n ? On : Off;
        }

        public void Kill() { Destroy(gameObject); }
    }
}
