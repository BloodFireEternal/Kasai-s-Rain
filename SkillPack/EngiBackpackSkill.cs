using EntityStates;
using R2API;
using R2API.Networking.Interfaces;
using RoR2;
using RoR2.Skills;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

namespace SkillPack
{
    // Engineer secondary alt "Backpack Sentry": a small sentry (mid-section and head) rides on the backpack and fires
    // a turret attack at your aim point. What it fires depends on your turret special: the stock sentry gives a single
    // beam shot, the walking sentry a quick burst, Swarm three mini beams.
    // Engineer utility alt "Overload": every one of your turrets sparks and malfunctions, then self-destructs in an AoE.
    public static class EngiBackpackSkill
    {
        public static SkillDef Secondary, Overload;

        public const float Cooldown = 1.0f;
        public const float SingleDamage = 1.5f, BurstDamage = 0.7f, MiniDamage = 0.5f;   // placeholders, x damage stat
        public const float OverloadCooldown = 5f, MalfunctionTime = 1.5f, OverloadDamage = 3f, OverloadRadius = 10f;

        public static void Register()
        {
            var engi = Plugin.LoadBody("Prefabs/CharacterBodies/EngiBody");
            if (!engi) { Plugin.Log.LogError("EngiBody not found, Backpack Sentry not added."); return; }
            var loc = engi.GetComponent<SkillLocator>();

            Secondary = Plugin.MakeSkill("EngiBackpackSentry", typeof(BackpackShotState), "Weapon", Cooldown, "Backpack Sentry",
                "A small sentry on your back fires a turret attack where you aim. It matches your turret: <style=cIsDamage>a beam shot</style>, " +
                "<style=cIsDamage>a quick burst</style> with the walking turret, or <style=cIsDamage>3 mini beams</style> with Swarm.");
            Secondary.isCombatSkill = true;
            Secondary.icon = Plugin.IconOf("RoR2/Base/Engi/EngiBodyPlaceTurret.asset");
            Plugin.AddVariant(engi, loc.secondary, Secondary);

            Overload = Plugin.MakeSkill("EngiOverload", typeof(OverloadState), "Weapon", OverloadCooldown, "Overload",
                "Your turrets spark and malfunction for 1.5s, then <style=cIsDamage>self-destruct</style> for <style=cIsDamage>300% damage</style> in a wide area.");
            Overload.isCombatSkill = true;
            Overload.icon = Plugin.IconOf("RoR2/Base/Engi/EngiBodyPlaceMine.asset") ?? Secondary.icon;
            Plugin.AddVariant(engi, loc.utility, Overload);

            engi.AddComponent<BackpackSentryVisual>();
            R2API.Networking.NetworkingAPI.RegisterMessageType<OverloadMessage>();
        }

        // 0 = stock sentry, 1 = walking sentry, 2 = Swarm.
        public static int TurretMode(SkillLocator sl)
        {
            var n = sl && sl.special && sl.special.skillDef ? sl.special.skillDef.skillName : "";
            if (n.Contains("Swarm")) return 2;
            if (n.Contains("Walker")) return 1;
            return 0;
        }

        // The engineer's own living turrets (stock, walking, Swarm minis).
        public static List<CharacterBody> TurretsOf(CharacterBody owner)
        {
            var list = new List<CharacterBody>();
            if (!owner || !owner.master) return list;
            foreach (var tc in TeamComponent.GetTeamMembers(owner.teamComponent.teamIndex))
            {
                var b = tc.body;
                if (!b || !b.master || !b.master.minionOwnership || b.master.minionOwnership.ownerMaster != owner.master) continue;
                string n = b.name;
                if (n.Contains("Turret") || n.Contains("SwarmMini")) list.Add(b);
            }
            return list;
        }
    }

    // Shows a little sentry (its mid-section and head) on the Engineer's back while the Backpack Sentry is equipped.
    public class BackpackSentryVisual : MonoBehaviour
    {
        GameObject visual;
        Transform headT, muzzleT;
        CharacterBody body;
        static bool logged;

        void Awake() { body = GetComponent<CharacterBody>(); }

        void Update()
        {
            bool want = body && body.skillLocator && body.skillLocator.secondary && body.skillLocator.secondary.skillDef == EngiBackpackSkill.Secondary;
            if (want && !visual) Build();
            else if (!want && visual) { Destroy(visual); visual = null; }
        }

        void Build()
        {
            try
            {
                var src = Plugin.Load<GameObject>("RoR2/Base/Engi/EngiTurretBody.prefab");
                var ml = src ? src.GetComponent<ModelLocator>() : null;
                var mdl = ml ? ml.modelTransform : null;
                var mt = body.modelLocator ? body.modelLocator.modelTransform : null;
                if (!mdl || !mt) { visual = new GameObject("BackpackSentryNone"); return; }

                visual = Object.Instantiate(mdl.gameObject);
                visual.name = "BackpackSentryVisual";
                foreach (var c in visual.GetComponentsInChildren<Component>(true))
                    if (!(c is Transform) && !(c is Renderer) && !(c is MeshFilter)) { try { Destroy(c); } catch { } }

                // Hide only the legs (and feet) so just the mid-section and head remain.
                foreach (var t in visual.GetComponentsInChildren<Transform>(true))
                {
                    string n = t.name.ToLower();
                    if (n.StartsWith("legjoint") || n.StartsWith("legbar") || n.StartsWith("toe") || n.StartsWith("footik")) t.localScale = Vector3.zero;
                    if (t.name == "Head") headT = t;
                    if (t.name == "Muzzle") muzzleT = t;
                }

                // Fuse the mount to the Engineer's backpack bone (searching the rig for it), so it moves with her back.
                if (!logged) foreach (var t in mt.GetComponentsInChildren<Transform>(true)) Plugin.Log.LogInfo("Engineer rig part: " + t.name);
                logged = true;
                Transform bone = null;
                foreach (var key in new[] { "backpack", "pack", "turretholster", "holster" })
                {
                    foreach (var t in mt.GetComponentsInChildren<Transform>(true))
                        if (t.name.ToLower().Contains(key)) { bone = t; break; }
                    if (bone) break;
                }
                if (!bone) foreach (var nm in new[] { "Chest", "Spine2", "spine.002", "Spine1", "Spine", "chest" })
                { var t = FindDeep(mt, nm); if (t) { bone = t; break; } }
                // The Engineer's backpack is part of her mesh (no bone of its own), so fix the mount to her chest bone
                // at the back, in world terms so the rig's bone scale cannot shrink or bury it.
                var parent = bone ? bone : mt;
                visual.transform.SetParent(parent, true);
                visual.transform.rotation = mt.rotation;
                visual.transform.position = parent.position - mt.forward * 0.45f + mt.up * 0.15f;
                float ps = Mathf.Max(0.0001f, parent.lossyScale.x);
                visual.transform.localScale = Vector3.one * (0.4f / ps);
                Plugin.Log.LogInfo("Backpack sentry mounted on: " + (bone ? bone.name : "model root") + ", head=" + (headT != null) + ", muzzle=" + (muzzleT != null));
            }
            catch (System.Exception e) { Plugin.Log.LogError("Backpack sentry visual: " + e); if (!visual) visual = new GameObject("BackpackSentryNone"); }
        }

        // The mount stays fused to the backpack; only the head swings to point where the Engineer aims.
        void LateUpdate()
        {
            if (!visual || !headT || !body || !body.inputBank) return;
            Vector3 aim = body.inputBank.aimDirection;
            Vector3 fwd = muzzleT ? muzzleT.forward : headT.forward;
            if (aim.sqrMagnitude < 0.01f || fwd.sqrMagnitude < 0.01f) return;
            headT.rotation = Quaternion.FromToRotation(fwd, aim) * headT.rotation;
        }

        static Transform FindDeep(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        void OnDestroy() { if (visual) Destroy(visual); }
    }

    public class BackpackShotState : BaseSkillState
    {
        int mode, shots, fired;
        float shotTimer;

        public override void OnEnter()
        {
            base.OnEnter();
            mode = EngiBackpackSkill.TurretMode(skillLocator);
            shots = mode == 1 ? 3 : 1;
            if (mode != 1) FireOnce();
        }

        Vector3 BackpackPos() => characterBody.corePosition + Vector3.up * 0.9f - gameObject.transform.forward * 0.3f;

        void FireOnce()
        {
            fired++;
            var ray = GetAimRay();
            var origin = BackpackPos();
            Vector3 target = ray.origin + ray.direction * 100f;
            if (Physics.Raycast(ray, out var hit, 100f, LayerIndex.world.mask | LayerIndex.entityPrecise.mask, QueryTriggerInteraction.Ignore)) target = hit.point;
            Vector3 dir = (target - origin).normalized;

            int beams = mode == 2 ? 3 : 1;
            float dmg = mode == 0 ? EngiBackpackSkill.SingleDamage : mode == 1 ? EngiBackpackSkill.BurstDamage : EngiBackpackSkill.MiniDamage;
            var tracer = Plugin.Load<GameObject>("RoR2/Base/Engi/TracerEngiTurret.prefab");
            var flash = Plugin.Load<GameObject>("RoR2/Base/Engi/MuzzleflashEngiTurret.prefab");
            if (flash) EffectManager.SpawnEffect(flash, new EffectData { origin = origin, rotation = Quaternion.LookRotation(dir), scale = mode == 2 ? 0.5f : 0.8f }, false);
            for (int i = 0; i < beams; i++)
            {
                var d = dir;
                if (beams > 1) d = Quaternion.AngleAxis((i - 1) * 4f, Vector3.up) * dir;   // three beams side by side
                new BulletAttack
                {
                    owner = gameObject, weapon = gameObject,
                    origin = origin, aimVector = d,
                    minSpread = 0f, maxSpread = 0f,
                    damage = damageStat * dmg,
                    force = 150f, procCoefficient = 1f,
                    isCrit = RollCrit(),
                    maxDistance = 120f, radius = mode == 2 ? 0.15f : 0.3f,
                    tracerEffectPrefab = tracer,
                    damageType = DamageType.Generic,
                    falloffModel = BulletAttack.FalloffModel.None
                }.Fire();
            }
        }

        public override void FixedUpdate()
        {
            base.FixedUpdate();
            if (mode == 1 && fired < shots)
            {
                shotTimer -= Time.fixedDeltaTime;
                if (shotTimer <= 0f) { shotTimer = 0.1f; FireOnce(); }
            }
            if (isAuthority && fixedAge >= 0.35f && fired >= shots) outer.SetNextStateToMain();
        }

        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Skill;
    }

    // Utility: tell the server to overload every one of the Engineer's turrets.
    public class OverloadState : BaseSkillState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            if (isAuthority)
            {
                if (NetworkServer.active) TurretOverload.StartAll(gameObject);
                else new OverloadMessage(gameObject).Send(R2API.Networking.NetworkDestination.Server);
                outer.SetNextStateToMain();
            }
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Any;
    }

    public class OverloadMessage : INetMessage
    {
        NetworkInstanceId netId;
        public OverloadMessage() { }
        public OverloadMessage(GameObject owner) { netId = owner.GetComponent<NetworkIdentity>().netId; }
        public void Serialize(NetworkWriter w) { w.Write(netId); }
        public void Deserialize(NetworkReader r) { netId = r.ReadNetworkId(); }
        public void OnReceived() { if (!NetworkServer.active) return; var o = Util.FindNetworkObject(netId); if (o) TurretOverload.StartAll(o); }
    }

    // Server-side, on a turret: sparks for a moment, then blows up in an AoE and is destroyed.
    public class TurretOverload : MonoBehaviour
    {
        GameObject owner; CharacterBody body;
        float timer, sparkTimer;

        public static void StartAll(GameObject ownerObj)
        {
            var ob = ownerObj.GetComponent<CharacterBody>();
            foreach (var t in EngiBackpackSkill.TurretsOf(ob))
            {
                if (t.GetComponent<TurretOverload>()) continue;
                var o = t.gameObject.AddComponent<TurretOverload>();
                o.owner = ownerObj; o.body = t; o.timer = EngiBackpackSkill.MalfunctionTime;
            }
        }

        void FixedUpdate()
        {
            if (!NetworkServer.active || !body) { Destroy(this); return; }
            timer -= Time.fixedDeltaTime;
            sparkTimer -= Time.fixedDeltaTime;
            if (sparkTimer <= 0f)
            {
                sparkTimer = 0.15f;
                var fx = Plugin.Load<GameObject>("RoR2/Base/Common/VFX/OmniExplosionVFX.prefab");
                if (fx) EffectManager.SpawnEffect(fx, new EffectData { origin = body.corePosition + Random.insideUnitSphere * 0.6f, scale = 0.35f }, true);
            }
            if (timer > 0f) return;

            var ob = owner ? owner.GetComponent<CharacterBody>() : null;
            if (ob)
            {
                new BlastAttack
                {
                    attacker = owner, inflictor = owner,
                    teamIndex = ob.teamComponent.teamIndex,
                    baseDamage = ob.damage * EngiBackpackSkill.OverloadDamage,
                    baseForce = 1500f,
                    position = body.corePosition,
                    radius = EngiBackpackSkill.OverloadRadius,
                    falloffModel = BlastAttack.FalloffModel.None,
                    crit = false, procCoefficient = 0.5f,
                    damageType = DamageType.Generic
                }.Fire();
            }
            var boom = Plugin.Load<GameObject>("RoR2/Base/Engi/OmniExplosionVFXEngiTurretDeath.prefab");
            if (boom) EffectManager.SpawnEffect(boom, new EffectData { origin = body.corePosition, scale = EngiBackpackSkill.OverloadRadius }, true);
            if (body.master) body.master.TrueKill(); else if (body.healthComponent) body.healthComponent.Suicide();
            Destroy(this);
        }
    }
}
