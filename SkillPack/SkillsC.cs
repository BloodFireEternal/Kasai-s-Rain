using EntityStates;
using R2API;
using RoR2;
using RoR2.Projectile;
using RoR2.Skills;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

namespace SkillPack
{
    // Void Fiend: Boil (secondary), Scrape (utility), Fuel (special) and the Implosion passive.
    public static class VoidKit
    {
        const string Body = "RoR2/DLC1/VoidSurvivor/VoidSurvivorBody.prefab";
        public static GameObject BoilProjectile;
        public static SkillDef ImplosionDef;

        public static void Register()
        {
            Kit.Reg(Body, "secondary", "VoidBoil", "Boil",
                "Lob a large void blast. Where it lands it leaves a <style=cIsVoid>void fog</style> for 6s that only harms enemies. <style=cIsVoid>Corrupted</style>: a larger fog that ticks faster for the same damage.",
                typeof(BoilState), 6f, "RoR2/DLC1/VoidSurvivor/FireCorruptBeam.asset");
            Kit.Reg(Body, "utility", "VoidScrape", "Scrape",
                "Become <style=cIsUtility>intangible</style> for 4s: enemies ignore you, nothing collides with you, and a void implosion wraps around you. When it ends you can be targeted and collided with again.",
                typeof(ScrapeState), 12f, "RoR2/DLC1/VoidSurvivor/FireCorruptBeam.asset", "Weapon", false);
            Kit.Reg(Body, "special", "VoidFuel", "Fuel",
                "Cripple an enemy: <style=cIsUtility>-5% movement, damage, attack speed and jump height</style> for 5s, stacking. Grants <style=cIsVoid>15% void meter</style>.",
                typeof(FuelState), 3f, "RoR2/DLC1/VoidSurvivor/FireCorruptBeam.asset");
            ContentAddition.AddEntityState(typeof(ImplosionState), out _);
            Kit.Try("Boil projectile", BuildBoil);
            Kit.Try("Void Fiend passive", BuildPassive);

            SkillOps.Add("fuel", (o, a, b, f1, f2, t) =>
            {
                var tb = t ? t.GetComponent<CharacterBody>() : null;
                if (!tb) return;
                tb.AddTimedBuff(Kit.FuelDebuff, 5f, 99);
                try
                {
                    var mt = tb.modelLocator ? tb.modelLocator.modelTransform : null;
                    var model = mt ? mt.GetComponent<CharacterModel>() : null;
                    var m0 = Plugin.Load<Material>("RoR2/Base/Common/matEnergyShield.mat");
                    if (model && m0)
                    {
                        var m = new Material(m0);
                        foreach (var pn in new[] { "_TintColor", "_Color", "_EmColor" }) if (m.HasProperty(pn)) m.SetColor(pn, new Color(0.5f, 0.15f, 0.8f, 1f));
                        var ov = tb.gameObject.AddComponent<TemporaryOverlay>();
                        ov.duration = 5f; ov.animateShaderAlpha = true; ov.alphaCurve = AnimationCurve.EaseInOut(0f, 0.8f, 1f, 0f);
                        ov.destroyComponentOnEnd = true; ov.originalMaterial = m; ov.AddToCharacerModel(model);
                    }
                }
                catch (System.Exception e) { Plugin.Log.LogWarning("Fuel overlay: " + e.Message); }
                Plugin.Log.LogInfo("Fuel applied to " + tb.name + ", stacks " + tb.GetBuffCount(Kit.FuelDebuff));
                var vsc = o.GetComponent<VoidSurvivorController>();
                if (vsc) vsc.AddCorruption(15f);
                Kit.Fx("RoR2/DLC1/VoidSurvivor/VoidSurvivorBeamImpact.prefab", tb.corePosition, 1.2f);
            });
            SkillOps.Add("scrape", (o, a, b, f1, f2, t) =>
            {
                var cb = o.GetComponent<CharacterBody>();
                if (!cb) return;
                cb.AddTimedBuff(RoR2Content.Buffs.Cloak, f1);
                cb.AddTimedBuff(RoR2Content.Buffs.HiddenInvincibility, f1);
            });
            SkillOps.Add("implode", (o, a, b, f1, f2, t) =>
            {
                Kit.Blast(o, a, 30f, 20f, 3000f);
                Kit.Fx("RoR2/Base/Nullifier/NullifierDeathBombExplosion.prefab", a, 6f);
            });
            SkillOps.Add("fog", (o, a, b, f1, f2, t) => Plugin.Instance.StartCoroutine(Fog(o, a, f1 > 0.5f)));
        }

        static void BuildBoil()
        {
            var src = Plugin.Load<GameObject>("RoR2/DLC1/VoidSurvivor/VoidSurvivorMegaBlasterBigProjectile.prefab");
            if (!src) return;
            BoilProjectile = PrefabAPI.InstantiateClone(src, "VoidBoilProjectile", true);
            var simple = BoilProjectile.GetComponent<ProjectileSimple>();
            if (simple) { simple.updateAfterFiring = false; simple.enableVelocityOverLifetime = false; simple.lifetime = 8f; }
            var rb = BoilProjectile.GetComponent<Rigidbody>();
            if (rb) rb.useGravity = true;
            BoilProjectile.AddComponent<BoilFog>();
            ContentAddition.AddProjectile(BoilProjectile);
        }

        static void BuildPassive()
        {
            var body = Plugin.Load<GameObject>(Body);
            if (!body) return;
            SkillDef Mk(string name, string title, string desc)
            {
                var d = ScriptableObject.CreateInstance<SkillDef>();
                d.skillName = name;
                d.skillNameToken = "SKILLPACK_" + name.ToUpper() + "_NAME";
                d.skillDescriptionToken = "SKILLPACK_" + name.ToUpper() + "_DESC";
                LanguageAPI.Add(d.skillNameToken, title);
                LanguageAPI.Add(d.skillDescriptionToken, desc);
                d.activationState = new SerializableEntityStateType(typeof(Idle));
                d.activationStateMachineName = "Weapon";
                d.baseMaxStock = 0; d.baseRechargeInterval = 0f;
                d.isCombatSkill = false;
                ContentAddition.AddSkillDef(d);
                return d;
            }
            var def0 = Mk("VoidFormPassive", "Void Form", "Fill the void meter to enter <style=cIsVoid>Corrupted</style> form.");
            ImplosionDef = Mk("VoidImplosionPassive", "Rinse",
                "When the void meter fills, you instead stand still and <style=cIsHealth>invulnerable</style> while a <style=cIsVoid>void implosion</style> charges, then detonate for massive damage around you. The meter empties; there is no Corrupted form.");
            var fam = ScriptableObject.CreateInstance<SkillFamily>();
            ((Object)fam).name = "VoidFiendPassiveFamily";
            fam.variants = new[]
            {
                new SkillFamily.Variant { skillDef = def0, viewableNode = new ViewablesCatalog.Node(def0.skillNameToken, false, null) },
                new SkillFamily.Variant { skillDef = ImplosionDef, viewableNode = new ViewablesCatalog.Node(ImplosionDef.skillNameToken, false, null) }
            };
            Kit.Defs["VoidImplosionPassive"] = ImplosionDef;
            ContentAddition.AddSkillFamily(fam);
            var gs = body.AddComponent<GenericSkill>();
            gs.skillName = "VoidFiendPassive";
            LanguageAPI.Add("SKILLPACK_VOIDPASSIVE_TITLE", "Passive");
            gs.loadoutTitleToken = "SKILLPACK_VOIDPASSIVE_TITLE";
            typeof(GenericSkill).GetField("_skillFamily", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public).SetValue(gs, fam);

            var harmony = new HarmonyLib.Harmony("com.bloodfireeternal.skillpack.voidpassive");
            harmony.Patch(typeof(EntityStates.VoidSurvivor.CorruptMode.CorruptMode).GetMethod("OnEnter",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly),
                prefix: new HarmonyLib.HarmonyMethod(typeof(VoidKit).GetMethod(nameof(PassivePrefix), System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)));
        }

        static bool PassivePrefix(EntityState __instance)
        {
            try
            {
                var outer = __instance.outer;
                var body = outer ? outer.GetComponent<CharacterBody>() : null;
                if (!body) return true;
                bool alt = false;
                foreach (var gs in body.GetComponents<GenericSkill>())
                    if (gs.skillName == "VoidFiendPassive" && gs.skillDef == ImplosionDef) alt = true;
                if (!alt) return true;
                var vsc = body.GetComponent<VoidSurvivorController>();
                if (NetworkServer.active && vsc) vsc.Network_corruption = vsc.minimumCorruption;
                if (body.hasEffectiveAuthority)
                {
                    var bodyMachine = EntityStateMachine.FindByCustomName(body.gameObject, "Body");
                    if (bodyMachine) bodyMachine.SetNextState(new ImplosionState());
                }
                outer.SetNextStateToMain();
                return false;
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Void passive prefix: " + e.Message); return true; }
        }

        static IEnumerator Fog(GameObject owner, Vector3 c, bool corrupted)
        {
            var body = owner ? owner.GetComponent<CharacterBody>() : null;
            if (!body) yield break;
            float radius = corrupted ? 14f : 9f, interval = corrupted ? 0.25f : 0.5f, t = 0f;
            var zone = new ZoneVisual(c, radius, new Color(0.55f, 0.2f, 0.9f));
            var inside = new HashSet<CharacterBody>();
            while (t < 6f)
            {
                foreach (var hc in Kit.Enemies(owner, c, radius))
                    Kit.Hit(hc, owner, body.damage * 1.05f, Vector3.zero, DamageType.Generic, 0.2f);
                inside.Clear();
                foreach (var cb in new List<CharacterBody>(CharacterBody.readOnlyInstancesList))
                    if (cb && Vector3.Distance(cb.corePosition, c) <= radius) inside.Add(cb);
                zone.Mark(inside);
                t += interval;
                yield return new WaitForSeconds(interval);
            }
            zone.Destroy();
        }
    }

    // Spawns the fog where the lobbed projectile is destroyed.
    public class BoilFog : MonoBehaviour
    {
        bool quitting;
        void OnApplicationQuit() { quitting = true; }
        void OnDestroy()
        {
            if (quitting || !NetworkServer.active) return;
            var pc = GetComponent<ProjectileController>();
            if (!pc || !pc.owner) return;
            var vsc = pc.owner.GetComponent<VoidSurvivorController>();
            SkillOps.Run(pc.owner, "fog", transform.position, Vector3.zero, vsc && vsc.isCorrupted ? 1f : 0f, 0f, null);
        }
    }

    public class BoilState : KState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            StartAimMode(0.6f, false);
            TryPlay(new[] { "Gesture, Override" }, new[] { "FireHandBeam", "ChargeHandBeam" }, 0.5f);
            if (isAuthority && VoidKit.BoilProjectile)
            {
                var ray = GetAimRay();
                var rot = Util.QuaternionSafeLookRotation(ray.direction + Vector3.up * 0.35f);
                ProjectileManager.instance.FireProjectile(VoidKit.BoilProjectile, ray.origin, rot, gameObject, damageStat * 9f, 400f, RollCrit(),
                    DamageColorIndex.Void, null, 38f);
            }
        }
        public override void FixedUpdate() { base.FixedUpdate(); if (isAuthority && fixedAge >= 0.5f) outer.SetNextStateToMain(); }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Skill;
    }

    public class ScrapeState : KState
    {
        const float Duration = 4f;
        int oldLayer; TemporaryOverlay overlay; bool changed; GameObject wrapFx, riftFx; float oldPenalty = 1f;
        public override void OnEnter()
        {
            base.OnEnter();
            if (isAuthority) Op("scrape", Vector3.zero, Vector3.zero, Duration);
            // half movement speed while scraping, and a void rift trailing the body
            if (characterMotor) { oldPenalty = characterMotor.walkSpeedPenaltyCoefficient; characterMotor.walkSpeedPenaltyCoefficient = 0.5f; }
            try
            {
                var vsc0 = GetComponent<VoidSurvivorController>();
                var rift = Plugin.Load<GameObject>(vsc0 && vsc0.isCorrupted ? "RoR2/DLC1/VoidSurvivor/VoidBlinkVfxCorrupted.prefab" : "RoR2/DLC1/VoidSurvivor/VoidBlinkVfx.prefab")
                           ?? Plugin.Load<GameObject>("RoR2/DLC1/VoidSurvivor/VoidBlinkVfx.prefab");
                if (rift)
                {
                    riftFx = Object.Instantiate(rift, characterBody.footPosition + Vector3.up * 0.5f, Quaternion.identity, transform);
                    foreach (var d in riftFx.GetComponentsInChildren<DestroyOnTimer>(true)) Destroy(d);
                    foreach (var ps in riftFx.GetComponentsInChildren<ParticleSystem>(true)) { var m = ps.main; m.loop = true; ps.Play(); }
                }
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Scrape rift: " + e.Message); }
            PlayEsc("RoR2/DLC1/VoidSurvivor/EntityStates.VoidSurvivor.Weapon.ChargeHandBeam.asset", "ChargeHandBeam", 0.4f);
            if (characterBody.hurtBoxGroup) characterBody.hurtBoxGroup.hurtBoxesDeactivatorCounter++;
            oldLayer = gameObject.layer;
            gameObject.layer = LayerIndex.fakeActor.intVal;
            if (characterMotor) characterMotor.Motor.RebuildCollidableLayers();
            changed = true;
            try
            {
                var mt = GetModelTransform();
                var model = mt ? mt.GetComponent<CharacterModel>() : null;
                var src0 = Plugin.Load<Material>("RoR2/Base/Common/matEnergyShield.mat") ?? Plugin.Load<Material>("RoR2/DLC1/MissileVoid/matEnergyShieldVoid.mat");
                Material src = null;
                if (src0)
                {
                    src = new Material(src0);
                    foreach (var pn in new[] { "_TintColor", "_Color", "_EmColor" })
                        if (src.HasProperty(pn)) src.SetColor(pn, new Color(0.55f, 0.2f, 0.9f, 1f));
                }
                if (model && src)
                {
                    overlay = gameObject.AddComponent<TemporaryOverlay>();
                    overlay.duration = Duration + 5f; overlay.animateShaderAlpha = true;
                    overlay.alphaCurve = AnimationCurve.Constant(0f, 1f, 1f);
                    overlay.destroyComponentOnEnd = true;
                    overlay.originalMaterial = src;
                    overlay.AddToCharacerModel(model);
                }
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Scrape overlay: " + e.Message); }
        }
        public override void FixedUpdate() { base.FixedUpdate(); if (isAuthority && fixedAge >= Duration) outer.SetNextStateToMain(); }
        public override void OnExit()
        {
            if (changed)
            {
                if (characterBody.hurtBoxGroup) characterBody.hurtBoxGroup.hurtBoxesDeactivatorCounter--;
                gameObject.layer = oldLayer;
                if (characterMotor) characterMotor.Motor.RebuildCollidableLayers();
            }
            if (riftFx) Destroy(riftFx);
            if (characterMotor) characterMotor.walkSpeedPenaltyCoefficient = oldPenalty;
            if (overlay) { overlay.RemoveFromCharacterModel(); Destroy(overlay); }
            base.OnExit();
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.PrioritySkill;
    }

    public class FuelState : KState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            StartAimMode(0.6f, false);
            if (!PlayEsc("RoR2/DLC1/VoidSurvivor/EntityStates.VoidSurvivor.Weapon.FireHandBeam.asset", "FireHandBeam", 0.4f))
                TryPlay(new[] { "Gesture, Override" }, new[] { "FireHandBeam", "ChargeHandBeam" }, 0.4f);
            var mf = Plugin.Load<GameObject>("RoR2/DLC1/VoidSurvivor/VoidSurvivorBeamMuzzleflash.prefab");
            if (mf) EffectManager.SimpleMuzzleFlash(mf, gameObject, "MuzzleHandBeam", false);
            if (!isAuthority) return;
            var ray = GetAimRay();
            var search = new BullseyeSearch
            {
                teamMaskFilter = TeamMask.GetEnemyTeams(characterBody.teamComponent.teamIndex),
                filterByLoS = false, searchOrigin = ray.origin, searchDirection = ray.direction,
                sortMode = BullseyeSearch.SortMode.Angle, maxDistanceFilter = 70f, maxAngleFilter = 12f
            };
            search.RefreshCandidates();
            HurtBox best = null;
            foreach (var h in search.GetResults()) { if (h && h.healthComponent && h.healthComponent.alive) { best = h; break; } }
            if (!best)   // wider fallback: nearest living enemy roughly in front
            {
                search.maxAngleFilter = 40f; search.RefreshCandidates();
                foreach (var h in search.GetResults()) { if (h && h.healthComponent && h.healthComponent.alive) { best = h; break; } }
            }
            Plugin.Log.LogInfo("Fuel: target " + (best ? best.healthComponent.body.name : "none"));
            if (best)
            {
                Vector3 start = ray.origin;
                var m = Muz("MuzzleHandBeam");
                if (m) start = m.position;
                Vector3 end = best.healthComponent.body.corePosition;
                var tr = Plugin.Load<GameObject>("RoR2/DLC1/VoidSurvivor/VoidSurvivorBeamTracer.prefab");
                if (tr) EffectManager.SpawnEffect(tr, new EffectData { origin = end, start = start }, false);
                Op("fuel", Vector3.zero, Vector3.zero, 0f, 0f, best.healthComponent.body.gameObject);
            }
            else if (activatorSkillSlot) activatorSkillSlot.AddOneStock();
        }
        public override void FixedUpdate() { base.FixedUpdate(); if (isAuthority && fixedAge >= 0.4f) outer.SetNextStateToMain(); }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Skill;
    }

    // The Implosion passive: stand still and invulnerable while it charges, then detonate.
    public class ImplosionState : BaseState
    {
        const float Duration = 3f;
        GameObject chargeFx; float oldPenalty = 1f;
        public override void OnEnter()
        {
            base.OnEnter();
            if (NetworkServer.active) characterBody.AddTimedBuff(RoR2Content.Buffs.HiddenInvincibility, Duration + 0.4f);
            if (characterMotor) { oldPenalty = characterMotor.walkSpeedPenaltyCoefficient; characterMotor.walkSpeedPenaltyCoefficient = 0f; }
            // Void Reaver implosion visual (replaces the red charge effect)
            var pf = Plugin.Load<GameObject>("RoR2/Base/Nullifier/NullifierDeathBombGhost.prefab");
            if (pf)
            {
                chargeFx = Object.Instantiate(pf, characterBody.corePosition, Quaternion.identity, transform);
                foreach (var c in chargeFx.GetComponentsInChildren<ProjectileGhostController>(true)) Destroy(c);
                foreach (var c in chargeFx.GetComponentsInChildren<ObjectScaleCurve>(true)) Destroy(c);
                chargeFx.transform.localScale = Vector3.one * 2f;
            }
        }
        public override void FixedUpdate()
        {
            base.FixedUpdate();
            if (!isAuthority) return;
            if (characterMotor) characterMotor.velocity = Vector3.zero;
            if (fixedAge >= Duration)
            {
                SkillOps.Send(gameObject, "implode", characterBody.corePosition, Vector3.zero, 0f, 0f, null);
                outer.SetNextStateToMain();
            }
        }
        public override void OnExit()
        {
            if (chargeFx) Destroy(chargeFx);
            if (characterMotor) characterMotor.walkSpeedPenaltyCoefficient = oldPenalty;
            base.OnExit();
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Frozen;
    }
}

namespace SkillPack
{
    // ---------------------------------------------------------------- Commando: Burst Fire
    public static class CommandoKit
    {
        public static void Register()
        {
            Kit.Reg("RoR2/Base/Commando/CommandoBody.prefab", "primary", "CommandoBurst", "Burst Fire",
                "Fire a burst of <style=cIsDamage>3 shots for 90% damage</style> each, alternating between guns every burst. On <style=cIsDamage>critical strike</style> the burst fires <style=cIsDamage>6 shots</style> instead.",
                typeof(BurstFireState), 0.8f, "RoR2/Base/Commando/CommandoBodyFirePistol.asset", "Weapon", true, false);
        }
    }

    public class BurstFireState : KState
    {
        static bool nextRight = true;
        int shots, total; float next; bool useRight, crit;
        public override void OnEnter()
        {
            base.OnEnter();
            crit = RollCrit();
            total = crit ? 6 : 3;
            useRight = nextRight; nextRight = !nextRight;
            StartAimMode(0.6f, false);
        }
        void Shoot()
        {
            string muz = useRight ? "MuzzleRight" : "MuzzleLeft";
            TryPlay(new[] { "Gesture Additive, Right", "Gesture, Additive" }, new[] { useRight ? "FirePistol, Right" : "FirePistol, Left", "FirePistol" }, 0.2f);
            var mf = Plugin.Load<GameObject>("RoR2/Base/Commando/MuzzleflashFMJ.prefab");
            if (mf) EffectManager.SimpleMuzzleFlash(mf, gameObject, muz, false);
            var ray = GetAimRay();
            new BulletAttack
            {
                owner = gameObject, weapon = gameObject, origin = ray.origin, aimVector = ray.direction, muzzleName = muz,
                damage = damageStat * 0.9f, force = 150f, procCoefficient = 1f, maxDistance = 200f, radius = 0.1f, isCrit = crit,
                minSpread = 0f, maxSpread = 0.8f, falloffModel = BulletAttack.FalloffModel.DefaultBullet,
                tracerEffectPrefab = Plugin.Load<GameObject>("RoR2/Base/Commando/TracerCommandoDefault.prefab"),
                hitEffectPrefab = Plugin.Load<GameObject>("RoR2/Base/Commando/HitsparkCommando.prefab")
            }.Fire();
        }
        public override void FixedUpdate()
        {
            base.FixedUpdate();
            if (!isAuthority) return;
            if (shots < total && fixedAge >= next)
            {
                Shoot(); shots++;
                next = fixedAge + 0.07f / Mathf.Max(1f, attackSpeedStat);
            }
            else if (shots >= total && fixedAge >= next + 0.2f) outer.SetNextStateToMain();
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Skill;
    }
}
