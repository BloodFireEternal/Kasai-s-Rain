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
    // ---------------------------------------------------------------- REX
    public static class RexKit
    {
        const string Roots = "RoR2/Base/Treebot/EntangleEffect.prefab";

        public static void Register()
        {
            const string body = "RoR2/Base/Treebot/TreebotBody.prefab";
            Kit.Reg(body, "utility", "RexGroundwork", "Groundwork",
                "Raise a <style=cIsUtility>zone of thorns</style> around you for 8s. Grounded enemies are <style=cIsDamage>damaged for every 5 meters they move</style> through the thorns and <style=cIsUtility>slowed by 10%</style>. Ground only.",
                typeof(GroundworkState), 16f, "RoR2/Base/Treebot/TreebotBodyFireFruitSeed.asset");
            Kit.Reg(body, "primary", "RexInvasiveIvy", "Invasive Ivy",
                "Send a <style=cIsUtility>slow-moving path of thorns</style> along the ground. Grounded enemies on the thorns take <style=cIsDamage>damage over time</style> and are slowed. Ground only.",
                typeof(InvasiveIvyState), 1.2f, "RoR2/Base/Treebot/TreebotBodyFireSyringe.asset", "Weapon", true, false);
            Kit.Reg(body, "secondary", "RexAerialIvy", "Aerial Ivy",
                "<style=cIsUtility>Hold to charge</style> a needle every 0.33s while harmless thorns grow around you. Release to <style=cIsDamage>erupt every needle</style> from the thorns for <style=cIsDamage>140% damage</style> each.",
                typeof(AerialIvyState), 3f, "RoR2/Base/Treebot/TreebotBodyPlantSonicBoom.asset");

            SkillOps.Add("groundwork", (o, a, b, f1, f2, t) => { Plugin.Log.LogInfo("REX Groundwork op at " + a); Plugin.Instance.StartCoroutine(Groundwork(o, a)); });
            SkillOps.Add("ivy", (o, a, b, f1, f2, t) => { Plugin.Log.LogInfo("REX Ivy op at " + a); Plugin.Instance.StartCoroutine(Ivy(o, a, b)); });
            Plugin.Log.LogInfo("REX skills registered");
        }

        public static GameObject RootsPrefab() => Plugin.Load<GameObject>(Roots);

        static bool Grounded(HealthComponent hc) => hc.body.characterMotor && hc.body.characterMotor.isGrounded;

        static IEnumerator Groundwork(GameObject owner, Vector3 c)
        {
            var body = owner ? owner.GetComponent<CharacterBody>() : null;
            if (!body) yield break;
            var last = new Dictionary<HealthComponent, Vector3>();
            var acc = new Dictionary<HealthComponent, float>();
            float t = 0f;
            while (t < 8f)
            {
                for (int k = 0; k < 3; k++)
                {
                    var o = Random.insideUnitCircle * 10f;
                    var p = c + new Vector3(o.x, 0f, o.y);
                    if (Physics.Raycast(p + Vector3.up * 5f, Vector3.down, out var h, 15f, LayerIndex.world.mask)) p = h.point;
                    Kit.Fx(Roots, p, 1.2f);
                }
                foreach (var hc in Kit.Enemies(owner, c, 10f))
                {
                    if (!Grounded(hc)) continue;
                    hc.body.AddTimedBuff(Kit.ThornSlow, 0.6f);
                    var fp = hc.body.footPosition;
                    if (last.TryGetValue(hc, out var lp))
                    {
                        float d = Vector2.Distance(new Vector2(fp.x, fp.z), new Vector2(lp.x, lp.z));
                        float total = (acc.TryGetValue(hc, out var a0) ? a0 : 0f) + d;
                        while (total >= 5f) { total -= 5f; Kit.Hit(hc, owner, body.damage * 1.2f, Vector3.zero, DamageType.Generic, 0.4f); }
                        acc[hc] = total;
                    }
                    last[hc] = fp;
                }
                t += 0.25f;
                yield return new WaitForSeconds(0.25f);
            }
        }

        static IEnumerator Ivy(GameObject owner, Vector3 start, Vector3 dir)
        {
            var body = owner ? owner.GetComponent<CharacterBody>() : null;
            if (!body) yield break;
            dir.y = 0f; dir.Normalize();
            var patches = new List<KeyValuePair<Vector3, float>>();
            Vector3 front = start; float travelled = 0f, spawnAcc = 0f, tick = 0f, t = 0f;
            while (t < 7f)
            {
                const float dt = 0.1f;
                if (travelled < 26f)
                {
                    Vector3 next = front + dir * 6f * dt;
                    if (Physics.Raycast(next + Vector3.up * 3f, Vector3.down, out var h, 10f, LayerIndex.world.mask)) next = h.point;
                    float step = Vector3.Distance(front, next);
                    travelled += step; spawnAcc += step; front = next;
                    if (spawnAcc >= 1.5f) { spawnAcc = 0f; patches.Add(new KeyValuePair<Vector3, float>(front, t + 4f)); Kit.Fx(Roots, front, 1.4f); }
                }
                patches.RemoveAll(p => p.Value < t);
                tick += dt;
                if (tick >= 0.4f)
                {
                    tick = 0f;
                    var hit = new HashSet<HealthComponent>();
                    foreach (var p in patches)
                        foreach (var hc in Kit.Enemies(owner, p.Key, 2.5f))
                        {
                            if (!Grounded(hc) || !hit.Add(hc)) continue;
                            hc.body.AddTimedBuff(Kit.ThornSlow, 0.8f);
                            Kit.Hit(hc, owner, body.damage * 0.4f, Vector3.zero, DamageType.Generic, 0.3f);
                        }
                }
                t += dt;
                yield return new WaitForSeconds(dt);
            }
        }
    }

    public class GroundworkState : KState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            Plugin.Log.LogInfo("REX Groundwork state entered (authority " + isAuthority + ", grounded " + (characterMotor && characterMotor.isGrounded) + ")");
            if (isAuthority)
            {
                if (characterMotor && characterMotor.isGrounded) Op("groundwork", characterBody.footPosition, Vector3.zero);
                else if (activatorSkillSlot) activatorSkillSlot.AddOneStock();
            }
        }
        public override void FixedUpdate() { base.FixedUpdate(); if (isAuthority && fixedAge >= 0.3f) outer.SetNextStateToMain(); }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Skill;
    }

    public class InvasiveIvyState : KState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            StartAimMode(0.5f, false);
            Plugin.Log.LogInfo("REX Invasive Ivy state entered (authority " + isAuthority + ", grounded " + (characterMotor && characterMotor.isGrounded) + ")");
            if (isAuthority)
            {
                if (characterMotor && characterMotor.isGrounded) Op("ivy", characterBody.footPosition, GetAimRay().direction);
            }
        }
        public override void FixedUpdate() { base.FixedUpdate(); if (isAuthority && fixedAge >= 0.8f) outer.SetNextStateToMain(); }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Skill;
    }

    public class AerialIvyState : KState
    {
        const int Max = 14;
        float interval; bool released;
        readonly List<GameObject> thorns = new List<GameObject>();
        public override void OnEnter()
        {
            base.OnEnter();
            Plugin.Log.LogInfo("REX Aerial Ivy state entered");
            float cs = activatorSkillSlot ? activatorSkillSlot.cooldownScale : 1f;
            interval = Mathf.Max(0.08f, 0.33f * cs);
        }
        void AddThorn()
        {
            float ang = thorns.Count * (360f / Max) * Mathf.Deg2Rad;
            var p = characterBody.footPosition + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * 2.4f;
            var pf = RexKit.RootsPrefab();
            GameObject g;
            if (pf)
            {
                g = Object.Instantiate(pf, p, Quaternion.identity);
                foreach (var d in g.GetComponentsInChildren<DestroyOnTimer>(true)) Object.Destroy(d);
                foreach (var e in g.GetComponentsInChildren<EffectComponent>(true)) Object.Destroy(e);
                g.transform.localScale = Vector3.one * 0.7f;
            }
            else g = new GameObject("thorn");
            g.transform.position = p;
            thorns.Add(g);
        }
        public override void FixedUpdate()
        {
            base.FixedUpdate();
            if (released) return;
            StartAimMode(0.3f, false);
            int n = Mathf.Min(Max, Mathf.FloorToInt(fixedAge / interval));
            while (thorns.Count < n) AddThorn();
            if (isAuthority && !inputBank.skill2.down && fixedAge > 0.15f)
            {
                released = true;
                var syr = Plugin.Load<GameObject>("RoR2/Base/Treebot/SyringeProjectile.prefab");
                var ray = GetAimRay();
                Vector3 aim = ray.origin + ray.direction * 45f;
                if (syr)
                    foreach (var th in thorns)
                    {
                        var pos = th.transform.position + Vector3.up * 0.6f;
                        var dir = (aim - pos).normalized + Random.insideUnitSphere * 0.03f;
                        ProjectileManager.instance.FireProjectile(syr, pos, Util.QuaternionSafeLookRotation(dir), gameObject, damageStat * 1.4f, 100f, RollCrit());
                    }
                outer.SetNextStateToMain();
            }
        }
        public override void OnExit()
        {
            foreach (var t in thorns) if (t) Object.Destroy(t);
            base.OnExit();
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.PrioritySkill;
    }

    // ---------------------------------------------------------------- Artificer: Winterhold
    public static class Winter
    {
        public static readonly Dictionary<HealthComponent, float> Frozen = new Dictionary<HealthComponent, float>();
        public static bool Dealing;

        public static void Register()
        {
            Kit.Reg("RoR2/Base/Mage/MageBody.prefab", "special", "MageWinterhold", "Winterhold",
                "<style=cIsUtility>Hold to charge</style> a winter storm, moving slower. It rages for 8s in a frost zone <style=cIsUtility>anchored to you</style>, hitting every enemy in it for <style=cIsDamage>800% damage per second</style>. " +
                "Enemies at <style=cIsHealth>25% health</style> are <style=cIsUtility>frozen</style> for 2s (renewed by the storm), and any other damage <style=cIsHealth>executes</style> them. " +
                "Portal bosses freeze at 12.5% and main bosses at 7.5%.",
                typeof(WinterholdState), 30f, "RoR2/Base/Mage/MageBodyIceBomb.asset");
            SkillOps.Add("winter", (o, a, b, f1, f2, t) => Plugin.Instance.StartCoroutine(Storm(o, a)));
            try
            {
                var harmony = new HarmonyLib.Harmony("com.bloodfireeternal.skillpack.winterhold");
                harmony.Patch(typeof(HealthComponent).GetMethod("TakeDamage", new[] { typeof(DamageInfo) }),
                    prefix: new HarmonyLib.HarmonyMethod(typeof(Winter).GetMethod(nameof(ExecutePrefix), System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)));
            }
            catch (System.Exception e) { Plugin.Log.LogError("Winterhold execute patch failed: " + e); }
        }

        static void ExecutePrefix(HealthComponent __instance, DamageInfo damageInfo)
        {
            if (Dealing || !NetworkServer.active || damageInfo == null || !__instance) return;
            if (!Frozen.TryGetValue(__instance, out float until)) return;
            if (Time.time > until) { Frozen.Remove(__instance); return; }
            damageInfo.damage = __instance.fullCombinedHealth * 10f + 1f;
            damageInfo.damageType = DamageType.BypassArmor | DamageType.BypassBlock | DamageType.BypassOneShotProtection;
        }

        static float Threshold(CharacterBody b)
        {
            if (!b.isBoss) return 0.25f;
            string n = b.name;
            if (n.Contains("Brother") || n.Contains("VoidRaidCrab") || n.Contains("FalseSon") || n.Contains("ScavLunar")) return 0.075f;
            if (n.Contains("TitanGold") || n.Contains("SuperRoboBall") || n.Contains("Aurelionite")) return 0.125f;
            return 0.25f;
        }

        const float StormRadius = 18f;

        static GameObject BuildAura(CharacterBody body)
        {
            try
            {
                var src = Plugin.Load<GameObject>("RoR2/Base/Icicle/IcicleAura.prefab");
                if (!src) return null;
                var go = Object.Instantiate(src);
                foreach (var c in go.GetComponentsInChildren<Component>(true))
                    if (!(c is Transform) && !(c is Renderer) && !(c is MeshFilter) && !(c is ParticleSystem)) { try { Object.Destroy(c); } catch { } }
                float r = 0f;
                foreach (var mr in go.GetComponentsInChildren<MeshRenderer>(true))
                { var mf = mr.GetComponent<MeshFilter>(); if (mf && mf.sharedMesh) r = Mathf.Max(r, mf.sharedMesh.bounds.extents.x * Mathf.Abs(mr.transform.lossyScale.x)); }
                go.transform.SetParent(body.transform, false);
                go.transform.position = body.footPosition + Vector3.up * 0.2f;
                go.transform.localScale = Vector3.one * (r > 0.05f ? StormRadius / r : StormRadius);
                foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true)) { var sh = ps.shape; sh.radius = StormRadius * 0.9f; ps.Play(); }
                Plugin.Log.LogInfo("Winterhold aura built, measured radius " + r);
                return go;
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Winterhold aura: " + e.Message); return null; }
        }

        static IEnumerator Storm(GameObject owner, Vector3 unused)
        {
            var body = owner ? owner.GetComponent<CharacterBody>() : null;
            if (!body) yield break;
            var aura = BuildAura(body);
            float t = 0f;
            while (t < 8f && body && body.healthComponent && body.healthComponent.alive)
            {
                Vector3 c = body.footPosition;
                var o = Random.insideUnitCircle * (StormRadius - 3f);
                Kit.Fx("RoR2/Base/ElementalRings/IceRingExplosion.prefab", c + new Vector3(o.x, 0.5f, o.y), 1.5f);
                foreach (var hc in Kit.Enemies(owner, c, StormRadius))
                {
                    Dealing = true;
                    Kit.Hit(hc, owner, body.damage * 2f, Vector3.zero, DamageType.Generic, 0.5f);
                    Dealing = false;
                    if (hc && hc.alive && hc.combinedHealthFraction <= Threshold(hc.body))
                    {
                        Frozen[hc] = Time.time + 2f;
                        var soh = hc.GetComponent<SetStateOnHurt>();
                        if (soh && soh.canBeFrozen) soh.SetFrozen(2f);
                    }
                }
                t += 0.25f;
                yield return new WaitForSeconds(0.25f);
            }
            if (aura) Object.Destroy(aura);
        }
    }

    public class WinterholdState : KState
    {
        const float Charge = 1.2f;
        bool fired; float handTimer;
        float oldPenalty = 1f;
        public override void OnEnter()
        {
            base.OnEnter();
            TryPlay(new[] { "Gesture, Override" }, new[] { "PrepWall" }, Charge);
            XiCastFx.Hands(FindModelChild("MuzzleLeft"), FindModelChild("MuzzleRight"), 1f);
            if (characterMotor) { oldPenalty = characterMotor.walkSpeedPenaltyCoefficient; characterMotor.walkSpeedPenaltyCoefficient = 0.4f; }
        }
        public override void FixedUpdate()
        {
            base.FixedUpdate();
            StartAimMode(0.3f, false);
            handTimer -= Time.fixedDeltaTime;
            if (!fired && handTimer <= 0f) { handTimer = 0.7f; XiCastFx.Hands(FindModelChild("MuzzleLeft"), FindModelChild("MuzzleRight"), Mathf.Lerp(0.8f, 1.8f, Mathf.Clamp01(fixedAge / Charge))); }
            if (fired || !isAuthority) return;
            if ((!inputBank.skill4.down && fixedAge >= 0.3f) || fixedAge >= Charge * 2f)
            {
                fired = true;
                if (fixedAge >= Charge)
                {
                    var ray = GetAimRay();
                    Vector3 c = Physics.Raycast(ray, out var h, 45f, LayerIndex.world.mask) ? h.point : ray.origin + ray.direction * 30f;
                    Op("winter", c, Vector3.zero);
                    TryPlay(new[] { "Gesture, Override" }, new[] { "FireWall" }, 0.4f);
                    XiCastFx.Hands(FindModelChild("MuzzleLeft"), FindModelChild("MuzzleRight"), 2f);
                }
                else if (activatorSkillSlot) activatorSkillSlot.AddOneStock();
                outer.SetNextStateToMain();
            }
        }
        public override void OnExit()
        {
            if (characterMotor) characterMotor.walkSpeedPenaltyCoefficient = oldPenalty;
            base.OnExit();
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.PrioritySkill;
    }

    // ---------------------------------------------------------------- Bandit: Escapist
    public static class BanditKit
    {
        public static void Register()
        {
            Kit.Reg("RoR2/Base/Bandit2/Bandit2Body.prefab", "utility", "BanditEscapist", "Escapist",
                "Throw a smoke bomb that lingers for 10s, <style=cIsUtility>cloaking every enemy and player</style> inside it. Leaving the zone keeps you hidden for 1 more second.",
                typeof(EscapistState), 25f, "RoR2/Base/Bandit2/ThrowSmokebomb.asset");
            SkillOps.Add("escapist", (o, a, b, f1, f2, t) => Plugin.Instance.StartCoroutine(Smoke(a)));
        }

        static IEnumerator Smoke(Vector3 c)
        {
            float t = 0f, fx = 0f;
            var zone = new ZoneVisual(c, 12f, new Color(0.6f, 0.62f, 0.66f));
            var inside = new HashSet<CharacterBody>();
            while (t < 10f)
            {
                if (fx <= 0f)
                {
                    fx = 0.6f;
                    Kit.Fx("RoR2/Base/Bandit2/Bandit2SmokeBomb.prefab", c, 1f);
                    for (int i = 0; i < 4; i++)   // smoke rolling across the whole zone
                    {
                        var o = Random.insideUnitCircle * 11f;
                        Kit.Fx("RoR2/Base/Bandit2/Bandit2SmokeBomb.prefab", c + new Vector3(o.x, 0.2f, o.y), 0.6f);
                    }
                }
                inside.Clear();
                foreach (var b in new List<CharacterBody>(CharacterBody.readOnlyInstancesList))
                    if (b && Vector3.Distance(b.corePosition, c) <= 12f) { b.AddTimedBuff(RoR2Content.Buffs.Cloak, 1f); inside.Add(b); }
                zone.Mark(inside);
                // nothing inside can be targeted: drop any lock-on an enemy already has on a body in the zone
                try
                {
                    foreach (var ai in Object.FindObjectsOfType<RoR2.CharacterAI.BaseAI>())
                    {
                        var cur = ai.currentEnemy;
                        if (cur != null && cur.characterBody && inside.Contains(cur.characterBody)) { cur.Reset(); ai.enemyAttention = 0f; }
                    }
                }
                catch { }
                t += 0.2f; fx -= 0.2f;
                yield return new WaitForSeconds(0.2f);
            }
            zone.Destroy();
        }
    }

    public class EscapistState : KState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            TryPlay(new[] { "Gesture, Additive", "Gesture, Override" }, new[] { "ThrowSmokebomb", "PrepSmokebomb" }, 0.4f);
            if (isAuthority)
            {
                var ray = GetAimRay();
                Vector3 c = Physics.Raycast(ray, out var h, 25f, LayerIndex.world.mask) ? h.point : characterBody.footPosition + ray.direction * 10f;
                Op("escapist", c, Vector3.zero);
            }
        }
        public override void FixedUpdate() { base.FixedUpdate(); if (isAuthority && fixedAge >= 0.4f) outer.SetNextStateToMain(); }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Skill;
    }

    // ---------------------------------------------------------------- Operator: Swap Protocol
    public static class OperatorKit
    {
        public static void Register()
        {
            Kit.Reg("RoR2/DLC3/Drone Tech/DroneTechBody.prefab", "utility", "OperatorSwapProtocol", "Swap Protocol",
                "<style=cIsUtility>Hold</style> to mark all your drones. Look at one and release to <style=cIsUtility>phase-swap places</style> with it.",
                typeof(SwapProtocolState), 8f, null);
            SkillOps.Add("swap", (o, a, b, f1, f2, t) =>
            {
                if (!t) return;
                Kit.Fx("RoR2/Base/Huntress/HuntressBlinkEffect.prefab", a, 1.5f);
                Kit.Fx("RoR2/Base/Huntress/HuntressBlinkEffect.prefab", b, 1.5f);
                TeleportHelper.TeleportGameObject(o, b);
                TeleportHelper.TeleportGameObject(t, a);
            });
        }
    }

    public class SwapProtocolState : KState
    {
        readonly Dictionary<CharacterBody, GameObject> icons = new Dictionary<CharacterBody, GameObject>();
        CharacterBody sel;

        IEnumerable<CharacterBody> Drones()
        {
            foreach (var b in CharacterBody.readOnlyInstancesList)
            {
                if (!b || b == characterBody || !b.master || !b.master.minionOwnership) continue;
                if (b.master.minionOwnership.ownerMaster == characterBody.master) yield return b;
            }
        }

        public override void FixedUpdate()
        {
            base.FixedUpdate();
            if (!isAuthority) return;
            var ray = GetAimRay();
            sel = null; float best = 0.96f;
            var live = new HashSet<CharacterBody>();
            foreach (var d in Drones())
            {
                live.Add(d);
                if (!icons.TryGetValue(d, out var ic) || !ic)
                {
                    var pf = Plugin.Load<GameObject>("RoR2/Base/Common/PoiPositionIndicator.prefab");
                    if (pf)
                    {
                        ic = Object.Instantiate(pf);
                        var pi = ic.GetComponent<PositionIndicator>();
                        if (pi) pi.targetTransform = d.coreTransform;
                        icons[d] = ic;
                    }
                }
                float dot = Vector3.Dot(ray.direction, (d.corePosition - ray.origin).normalized);
                if (dot > best) { best = dot; sel = d; }
            }
            foreach (var kv in icons)
            {
                if (!kv.Value) continue;
                var pi = kv.Value.GetComponent<PositionIndicator>();
                float s = kv.Key == sel ? 1.8f : 1f;
                if (pi && pi.insideViewObject) pi.insideViewObject.transform.localScale = Vector3.one * s;
            }
            if (!inputBank.skill3.down && fixedAge > 0.15f)
            {
                if (sel) Op("swap", characterBody.corePosition, sel.corePosition, 0f, 0f, sel.gameObject);
                else if (activatorSkillSlot) activatorSkillSlot.AddOneStock();
                outer.SetNextStateToMain();
            }
        }

        public override void OnExit()
        {
            foreach (var kv in icons) if (kv.Value) Object.Destroy(kv.Value);
            icons.Clear();
            base.OnExit();
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.PrioritySkill;
    }

    // ---------------------------------------------------------------- Engineer: Sound Wave Projector
    public static class SoundKit { public static BuffDef Slow; }

    public static class SoundWaveKit
    {
        public static void Register()
        {
            // a 10% slow that adds onto every other slow
            SoundKit.Slow = Kit.NewBuff("SkillPackSoundSlow", new Color(0.5f, 1f, 0.7f), true, false);
            R2API.RecalculateStatsAPI.GetStatCoefficients += (body, args) =>
            {
                if (body && SoundKit.Slow && body.HasBuff(SoundKit.Slow)) args.moveSpeedReductionMultAdd += 0.10f;
            };
            Kit.Reg("RoR2/Base/Engi/EngiBody.prefab", "primary", "EngiSoundWave", "Sound Wave Projector",
                "Fire sound waves from both shoulder cannons, hitting enemies in a long cone in front of each <style=cIsDamage>4 times for 35% damage</style>, <style=cIsUtility>slowing them by 10%</style> (stacks with other slows). No push.",
                typeof(SoundWaveState), 0.5f, "RoR2/Base/Engi/EngiBodyFireGrenade.asset", "Weapon", true, false);
            SkillOps.Add("soundwave", (o, a, b, f1, f2, t) => Plugin.Instance.StartCoroutine(Wave(o, a, b)));
        }

        static IEnumerator Wave(GameObject owner, Vector3 origin, Vector3 dir)
        {
            var body = owner ? owner.GetComponent<CharacterBody>() : null;
            if (!body) yield break;
            for (int hitNo = 0; hitNo < 4; hitNo++)
            {
                foreach (var hc in Kit.Enemies(owner, origin + dir * 12f, 17f))
                {
                    var v = hc.body.corePosition - origin;
                    if (v.magnitude > 24f || Vector3.Angle(dir, v) > 40f) continue;
                    Kit.Hit(hc, owner, body.damage * 0.35f, Vector3.zero, DamageType.Generic, 0.3f);
                    hc.body.AddTimedBuff(SoundKit.Slow, 1.2f);
                }
                yield return new WaitForSeconds(0.1f);
            }
        }
    }

    public class SoundWaveState : KState
    {
        float next; SoundWavePulser left, right;
        public override void OnEnter()
        {
            base.OnEnter();
            TryPlay(new[] { "Gesture, Additive", "Gesture, Override" }, new[] { "FireGrenade", "FireGrenades" }, 0.4f);
            // a constant pulse animation anchored to each shoulder cannon for as long as the button is held
            var l = Muz("MuzzleLeft", "MuzzleGrenadeL", "HandL"); var r = Muz("MuzzleRight", "MuzzleGrenadeR", "HandR");
            if (l) left = SoundWavePulser.Make(l); if (r) right = SoundWavePulser.Make(r);
        }
        public override void OnExit()
        {
            if (left) left.Stop(); if (right) right.Stop();
            base.OnExit();
        }
        public override void FixedUpdate()
        {
            base.FixedUpdate();
            if (!isAuthority) return;
            StartAimMode(0.4f, false);
            if (fixedAge >= next)
            {
                next = fixedAge + 0.5f / Mathf.Max(0.5f, attackSpeedStat);
                var ray = GetAimRay();
                Op("soundwave", ray.origin, ray.direction);
            }
            if (left) left.Dir = GetAimRay().direction; if (right) right.Dir = GetAimRay().direction;
            if (!inputBank.skill1.down && fixedAge > 0.45f) outer.SetNextStateToMain();
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Skill;
    }

    // Rings of sound that keep rolling out of an anchor point along the aim direction while it exists.
    public class SoundWavePulser : MonoBehaviour
    {
        public Transform anchor; public Vector3 Dir = Vector3.forward;
        bool stopping; float master, stopT;
        public void Stop() { stopping = true; }
        class Ring { public LineRenderer lr; public float age; }
        readonly List<Ring> rings = new List<Ring>();
        float timer; Material mat;
        const float Life = 0.7f, Reach = 22f, Spread = 0.7f;   // tan(~35 degrees)

        public static SoundWavePulser Make(Transform anchor)
        {
            var go = new GameObject("SoundWavePulser");
            var p = go.AddComponent<SoundWavePulser>(); p.anchor = anchor;
            var src = Plugin.Load<Material>("RoR2/DLC1/MajorAndMinorConstruct/matMajorConstructBeam.mat");
            if (src) { p.mat = new Material(src); foreach (var n in new[] { "_TintColor", "_Color" }) if (p.mat.HasProperty(n)) p.mat.SetColor(n, new Color(0.55f, 1f, 0.7f, 0.6f)); }
            return p;
        }

        void Update()
        {
            if (!anchor) { Destroy(gameObject); return; }
            // smooth fade in when it starts, fade out (no shrinking) when it stops
            if (stopping) { stopT += Time.deltaTime; master = Mathf.Clamp01(1f - stopT / 0.35f); if (stopT > 0.4f && rings.Count == 0 || stopT > 1f) { Destroy(gameObject); return; } }
            else master = Mathf.Min(1f, master + Time.deltaTime / 0.25f);
            timer -= Time.deltaTime;
            if (!stopping && timer <= 0f)
            {
                timer = 0.18f;
                var g = new GameObject("Ring"); g.transform.SetParent(transform, false);
                var lr = g.AddComponent<LineRenderer>();
                lr.loop = true; lr.useWorldSpace = true; lr.positionCount = 20; lr.widthMultiplier = 0.1f;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (mat) lr.sharedMaterial = mat;
                rings.Add(new Ring { lr = lr });
            }
            Vector3 d = Dir.sqrMagnitude > 0.01f ? Dir.normalized : anchor.forward;
            Vector3 u = Vector3.Cross(d, Vector3.up); if (u.sqrMagnitude < 0.01f) u = Vector3.right; u.Normalize();
            Vector3 v = Vector3.Cross(d, u);
            for (int i = rings.Count - 1; i >= 0; i--)
            {
                var r = rings[i]; r.age += Time.deltaTime;
                float k = r.age / Life;
                if (k >= 1f) { Destroy(r.lr.gameObject); rings.RemoveAt(i); continue; }
                float dist = k * Reach, rad = 0.15f + dist * Spread * 0.5f;
                Vector3 c = anchor.position + d * dist;
                for (int j = 0; j < 20; j++)
                {
                    float a = j * Mathf.PI * 2f / 20f;
                    r.lr.SetPosition(j, c + (u * Mathf.Cos(a) + v * Mathf.Sin(a)) * rad);
                }
                float al = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(k / 0.2f)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - k) / 0.6f)) * 0.7f * master;
                r.lr.startColor = r.lr.endColor = new Color(0.6f, 1f, 0.75f, al);
                r.lr.widthMultiplier = 0.08f + 0.1f * k;
            }
        }
    }

    // ---------------------------------------------------------------- Acrid: Spew
    // Uses the game's own Cloying Breath (the same state, projectile and mouth muzzle), as a primary.
    public static class SpewKit
    {
        public static void Register()
        {
            SpewPuff.Get();
            var def = Kit.Reg("RoR2/Base/Croco/CrocoBody.prefab", "primary", "CrocoSpew", "Spew",
                "<style=cIsDamage>Hold</style> to breathe a rapid, short-range cone of acid gas, hitting for <style=cIsDamage>22% damage</style> per puff. Leaves nothing on the ground.",
                typeof(SpewState), 0f, "RoR2/Base/Croco/Skills.Croco.CloyingBreath.asset", "Weapon", true, false);
            Plugin.Log.LogInfo("Spew registered: " + (def != null));
        }
    }

    public static class SpewPuff
    {
        static GameObject prefab; static bool tried;
        // a short, small puff of Cloying Breath's gas: it dies quickly and leaves nothing on the ground
        public static GameObject Get()
        {
            if (tried) return prefab ?? Plugin.Load<GameObject>("RoR2/Base/Croco/CrocoBreathProjectile.prefab");
            tried = true;
            try
            {
                var src = Plugin.Load<GameObject>("RoR2/Base/Croco/CrocoBreathProjectile.prefab");
                if (!src) return null;
                var c = R2API.PrefabAPI.InstantiateClone(src, "KasaiSpewPuff", true);
                foreach (var z in c.GetComponentsInChildren<ProjectileDotZone>(true)) Object.Destroy(z);
                foreach (var z in c.GetComponentsInChildren<ProjectileImpactExplosion>(true))
                { z.childrenProjectilePrefab = null; z.childrenCount = 0; z.lifetime = 0.35f; z.destroyOnWorld = true; z.destroyOnEnemy = false; }
                foreach (var z in c.GetComponentsInChildren<ProjectileSimple>(true)) { z.lifetime = 0.35f; z.desiredForwardSpeed = 38f; }
                foreach (var z in c.GetComponentsInChildren<DestroyOnTimer>(true)) z.duration = 0.35f;
                var rb = c.GetComponent<Rigidbody>(); if (rb) rb.useGravity = false;
                R2API.ContentAddition.AddProjectile(c);
                prefab = c;
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Spew puff: " + e.Message); }
            return prefab ?? Plugin.Load<GameObject>("RoR2/Base/Croco/CrocoBreathProjectile.prefab");
        }
    }

    public class SpewState : KState
    {
        float next;
        public override void OnEnter() { base.OnEnter(); StartAimMode(1f, false); }
        public override void FixedUpdate()
        {
            base.FixedUpdate();
            if (!isAuthority) return;
            if (!inputBank || !inputBank.skill1.down) { outer.SetNextStateToMain(); return; }
            StartAimMode(0.5f, false);
            if (fixedAge < next) return;
            next = fixedAge + 0.07f / Mathf.Max(1f, attackSpeedStat);
            var proj = SpewPuff.Get();
            if (!proj) return;
            var r = GetAimRay();
            var d = Util.ApplySpread(r.direction, 0f, 9f, 1f, 1f, 0f, 0f);
            ProjectileManager.instance.FireProjectile(proj, r.origin + r.direction * 1.2f, Util.QuaternionSafeLookRotation(d), gameObject, damageStat * 0.22f, 0f, RollCrit());
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Any;
    }
}
