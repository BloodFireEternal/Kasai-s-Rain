using EntityStates;
using R2API;
using RoR2;
using RoR2.Projectile;
using RoR2.Skills;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

namespace SkillPack
{
    // Huntress secondary alt. Everything is reused from the base game: a scaled clone of the Laser Glaive
    // projectile (and its ghost), her ThrowGlaive animation and sound, and the Laser Glaive icon.
    public static class SeverSkill
    {
        public static SkillDef Def;
        public static GameObject Projectile;

        public const float Scale = 3f;           // giant glaive
        public const float MaxDistance = 35f;
        public const float Speed = 40f;
        public const float TickInterval = 0.2f;  // each enemy is re-hit this often
        public const float DamageCoefficient = 1.2f;   // per tick

        public static void Register()
        {
            var huntress = Plugin.LoadBody("Prefabs/CharacterBodies/HuntressBody");
            if (!huntress) { Plugin.Log.LogError("HuntressBody not found, Sever not added."); return; }

            Def = Plugin.MakeSkill("HuntressSever", typeof(SeverThrowState), "Weapon", 6f,
                "Sever",
                "Throw a <style=cIsDamage>giant glaive</style> that flies out and brakes smoothly, then boomerangs back to you, " +
                "spinning and hitting enemies every 0.2s for <style=cIsDamage>120% damage</style>.");
            Def.isCombatSkill = true;

            // Reuse the Laser Glaive icon (her alt primary); fall back to her first secondary icon.
            var loc = huntress.GetComponent<SkillLocator>();
            Def.icon = Plugin.IconOf("RoR2/Base/Huntress/HuntressBodyGlaive.asset");

            Plugin.AddVariant(huntress, loc.secondary, Def);
            BuildProjectile();
        }

        static void BuildProjectile()
        {
            // The Laser Glaive is an orb, not a projectile, so there is no glaive projectile to clone. Use Commando's
            // piercing FMJ projectile (it already has the hitbox + overlap attack) and give it the glaive's own visual.
            var src = Plugin.Load<GameObject>("RoR2/Base/Commando/FMJRamping.prefab");
            if (!src) { Plugin.Log.LogError("FMJ projectile not found, Sever has no projectile."); return; }

            Projectile = PrefabAPI.InstantiateClone(src, "SeverGlaive", true);

            // Strip the original's steering/impact behaviours; Sever drives its own motion.
            var keep = new HashSet<System.Type> {
                typeof(ProjectileController), typeof(ProjectileDamage), typeof(ProjectileOverlapAttack),
                typeof(ProjectileNetworkTransform), typeof(TeamFilter), typeof(HitBoxGroup) };
            foreach (var c in Projectile.GetComponents<MonoBehaviour>())
            {
                if (keep.Contains(c.GetType()) || c is NetworkIdentity) continue;
                if (c.GetType().Namespace == "RoR2.Projectile") Object.DestroyImmediate(c);
            }

            GameObject visualRoot = null;
            var pc = Projectile.GetComponent<ProjectileController>();
            // Prefer the real, solid glaive model and material; the orb effect only carries blue additive glow and pulsing.
            var solid = Plugin.Load<GameObject>("RoR2/Base/Huntress/mdlHuntressGlaive.fbx");
            var solidMat = Plugin.Load<Material>("RoR2/Base/Huntress/matHuntressGlaive.mat");
            var visual = solid ? null : Plugin.Load<GameObject>("RoR2/Base/Huntress/HuntressGlaiveOrbEffect.prefab");
            if (solid)
            {
                var m = Object.Instantiate(solid, Projectile.transform);
                m.name = "SeverGlaiveModel";
                m.transform.localPosition = Vector3.zero; m.transform.localRotation = Quaternion.identity;
                foreach (var c in m.GetComponentsInChildren<Component>(true))
                    if (!(c is Transform) && !(c is Renderer) && !(c is MeshFilter)) { try { Object.DestroyImmediate(c); } catch { } }
                foreach (var r in m.GetComponentsInChildren<Renderer>(true)) { if (solidMat) r.sharedMaterial = solidMat; r.enabled = true; }
                m.SetActive(true);
                visualRoot = m;
                Plugin.Log.LogInfo("Sever: using the solid Huntress glaive model, renderers=" + m.GetComponentsInChildren<Renderer>(true).Length + " material=" + (solidMat ? solidMat.name : "none"));
            }
            if (pc) pc.ghostPrefab = null;   // the glaive model is a child of the projectile, not a separate ghost
            if (visual)
            {
                var model = Object.Instantiate(visual, Projectile.transform);   // child of the prefab clone
                model.name = "SeverGlaiveModel";
                visualRoot = model;
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                // Effect prefab -> plain visual: drop the effect/orb scripts, keep meshes, trails and particles.
                foreach (var wanted in new[] { "OrbEffect", "VFXAttributes", "EffectComponent", "DestroyOnTimer", "ShakeEmitter", "DestroyOnParticleEnd" })
                    foreach (var mb in model.GetComponentsInChildren<MonoBehaviour>(true))
                        if (mb && mb.GetType().Name == wanted) Object.DestroyImmediate(mb);
                foreach (var ps in model.GetComponentsInChildren<ParticleSystem>(true)) Object.DestroyImmediate(ps.gameObject);
                foreach (var l in model.GetComponentsInChildren<Light>(true)) Object.DestroyImmediate(l);
                foreach (var r in model.GetComponentsInChildren<Renderer>(true))
                {
                    // Keep only the solid glaive: drop trails, particle/line renderers and additive/distortion quads (the blue pulse).
                    string sh = r.sharedMaterial && r.sharedMaterial.shader ? r.sharedMaterial.shader.name : "none";
                    bool junk = r is TrailRenderer || r is ParticleSystemRenderer || r is LineRenderer
                                || r.name.ToLower().Contains("donut") || sh.Contains("Cloud Remap") || sh.Contains("Distortion");
                    Plugin.Log.LogInfo("Sever glaive renderer: " + r.name + " (" + r.GetType().Name + ", shader " + sh + ") " + (junk ? "REMOVED" : "kept"));
                    if (junk) Object.DestroyImmediate(r); else r.enabled = true;
                }
                model.SetActive(true);
                Plugin.Log.LogInfo("Sever glaive model renderers: " + model.GetComponentsInChildren<Renderer>(true).Length);
            }
            else Plugin.Log.LogError("Sever: Laser Glaive visual not found.");
            // Anything else visual left on the projectile itself (not the glaive model) is the stray blue pulse: remove it.
            foreach (var r in Projectile.GetComponentsInChildren<Renderer>(true))
                if (!r.transform.IsChildOf(visualRoot ? visualRoot.transform : Projectile.transform) || !visualRoot) { if (visualRoot) { Plugin.Log.LogInfo("Sever stray renderer removed: " + r.name); Object.DestroyImmediate(r); } }
            foreach (var ps in Projectile.GetComponentsInChildren<ParticleSystem>(true)) { Plugin.Log.LogInfo("Sever stray particles removed: " + ps.name); Object.DestroyImmediate(ps.gameObject); }
            foreach (var l in Projectile.GetComponentsInChildren<Light>(true)) { Plugin.Log.LogInfo("Sever stray light removed: " + l.name); Object.DestroyImmediate(l.gameObject); }
            Projectile.transform.localScale *= Scale;

            var overlap = Projectile.GetComponent<ProjectileOverlapAttack>();
            if (overlap)
            {
                overlap.damageCoefficient = 1f;       // ProjectileDamage already carries the skill's 120%
                overlap.resetInterval = TickInterval; // rapid, repeated hits on everything it passes through
                overlap.overlapProcCoefficient = 0.5f;
            }
            else Plugin.Log.LogWarning("Sever: the glaive prefab has no ProjectileOverlapAttack, so it will not deal damage.");

            Projectile.AddComponent<SeverGlaive>();
            ContentAddition.AddProjectile(Projectile);
        }
    }

    // Same wind-up and spin throw as the Laser Glaive: plays the base game's animation and sound.
    public class SeverThrowState : BaseState
    {
        float duration, fireTime; bool fired;

        public override void OnEnter()
        {
            base.OnEnter();
            duration = 0.9f / attackSpeedStat;
            fireTime = 0.35f * duration;
            StartAimMode(2f, false);
            PlayAnimation("Gesture, Override", "ThrowGlaive", "ThrowGlaive.playbackRate", duration);
        }

        public override void FixedUpdate()
        {
            base.FixedUpdate();
            if (!fired && fixedAge >= fireTime) { fired = true; Fire(); }
            if (fixedAge >= duration && isAuthority) outer.SetNextStateToMain();
        }

        void Fire()
        {
            Util.PlaySound(EntityStates.Huntress.HuntressWeapon.ThrowGlaive.attackSoundString, gameObject);
            Plugin.Log.LogInfo("Sever thrown (authority=" + isAuthority + ", projectile=" + (SeverSkill.Projectile ? "ok" : "MISSING") + ")");
            if (!isAuthority || !SeverSkill.Projectile) return;
            Ray aim = GetAimRay();
            ProjectileManager.instance.FireProjectile(SeverSkill.Projectile, aim.origin,
                Util.QuaternionSafeLookRotation(aim.direction), gameObject,
                damageStat * SeverSkill.DamageCoefficient, 0f, RollCrit());
        }

        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.PrioritySkill;
    }

    // Server-side motion for the glaive: constant braking to a stop at max range (or just short of a wall),
    // then accelerates home toward the Huntress and is caught.
    public class SeverGlaive : MonoBehaviour
    {
        const float Lifetime = 9f, CatchRadius = 2.5f, WallMargin = 0.5f, SpinDegPerSec = 1080f;

        ProjectileController pc;
        Rigidbody rb;
        Vector3 dir, startPos;
        float v, baseDecel, age;
        bool returning; float hang, logTimer;
        const float HangTime = 1f, ReturnAccel = 70f;

        void Start()
        {
            pc = GetComponent<ProjectileController>();
            rb = GetComponent<Rigidbody>();
            if (rb) { rb.isKinematic = true; rb.useGravity = false; }
            startPos = transform.position;
            Plugin.Log.LogInfo("Sever glaive started at " + transform.position + " server=" + NetworkServer.active + " rigidbody=" + (rb != null)
                + " overlap=" + (GetComponent<ProjectileOverlapAttack>() != null) + " hitboxes=" + GetComponentsInChildren<HitBox>(true).Length
                + " renderers=" + GetComponentsInChildren<Renderer>(true).Length);
            dir = transform.forward;
            v = SeverSkill.Speed;
            // Stop exactly at max distance: a = v^2 / (2D)
            baseDecel = v * v / (2f * SeverSkill.MaxDistance);
        }

        void FixedUpdate()
        {
            transform.Rotate(Vector3.up, SpinDegPerSec * Time.fixedDeltaTime, Space.Self);   // visual spin
            if (!NetworkServer.active) return;

            age += Time.fixedDeltaTime;
            var owner = pc ? pc.owner : null;
            if (!owner || age > Lifetime) { Plugin.Log.LogInfo("Sever glaive removed (owner " + (owner ? "ok" : "missing") + ", age " + age.ToString("0.0") + ")"); Destroy(gameObject); return; }

            float dt = Time.fixedDeltaTime;
            Vector3 pos = transform.position;

            if (!returning)
            {
                float remaining = Mathf.Max(SeverSkill.MaxDistance - Vector3.Distance(startPos, pos), 0.1f);
                float a = Mathf.Max(baseDecel, v * v / (2f * remaining));

                // Smooth wall stop: if a wall lies inside the stopping distance, brake to stop just short of it.
                float stopDist = v * v / (2f * a);
                if (age > 0.2f && Physics.SphereCast(pos, 0.4f, dir, out var hit, stopDist + 1f, LayerIndex.world.mask, QueryTriggerInteraction.Ignore)
                    && hit.distance > 0.05f && Vector3.Dot(hit.normal, dir) < -0.2f)
                {
                    float room = Mathf.Max(hit.distance - WallMargin, 0.1f);
                    a = Mathf.Max(a, v * v / (2f * room));
                }

                v -= a * dt;
                logTimer -= dt;
                if (logTimer <= 0f && age < 4f) { logTimer = 0.5f; Plugin.Log.LogInfo("Sever glaive t=" + age.ToString("0.0") + " v=" + v.ToString("0.0") + " dist=" + Vector3.Distance(startPos, pos).ToString("0.0") + " out=" + !returning); }
                if (v <= 0.5f) { v = 0f; hang += dt; if (hang >= HangTime) returning = true; }   // hangs in the air, spinning
                else Move(pos + dir * v * dt);
            }
            else
            {
                var body = owner.GetComponent<CharacterBody>();
                Vector3 home = body ? body.corePosition : owner.transform.position;
                Vector3 to = home - pos;
                if (to.magnitude <= CatchRadius) { Destroy(gameObject); return; }   // caught
                v = Mathf.Min(v + ReturnAccel * dt, SeverSkill.Speed + 10f);
                Move(pos + to.normalized * v * dt);
            }
        }

        void Move(Vector3 p)
        {
            transform.position = p;                  // the rigidbody is kinematic, so it follows the transform
            if (rb) rb.position = p;
        }
    }
}
