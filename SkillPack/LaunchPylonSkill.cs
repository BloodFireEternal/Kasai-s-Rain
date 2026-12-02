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
    // Loader special alt. A throwable jump pad: the M551 Pylon's own model (cloned from its projectile),
    // flipped upside down. It lands on the ground and launches allies who step on it straight up with an
    // electrical effect. Reuses the pylon's model, throw animation and sound, the lightning impact effect and
    // the pylon's icon.
    public static class LaunchPylonSkill
    {
        public static SkillDef Def;
        public static GameObject Projectile;

        public const float Cooldown = 15f;
        public const float PadLifetime = 20f;
        public const float ThrowSpeed = 35f;
        public const float LaunchHeight = 30f;     // "a decent distance" up, in meters
        public const float PadRadius = 3f;
        public const float PerBodyDelay = 1.0f;    // a body cannot be re-launched for this long

        public static void Register()
        {
            var loader = Plugin.LoadBody("Prefabs/CharacterBodies/LoaderBody");
            if (!loader) { Plugin.Log.LogError("LoaderBody not found, Launch Pylon not added."); return; }
            var loc = loader.GetComponent<SkillLocator>();

            Def = Plugin.MakeSkill("LoaderLaunchPylon", typeof(ThrowLaunchPylonState), "Weapon", Cooldown, "Launch Pylon",
                "Throw a pylon that lands upside down as a <style=cIsUtility>launch pad</style>. Allies who step on it are " +
                "blasted <style=cIsUtility>straight up</style> by an electric shock. Lasts 20s.");
            Def.isCombatSkill = false;

            // Reuse the M551 Pylon icon.
            Def.icon = Plugin.IconOf("RoR2/Base/Loader/ThrowPylon.asset");
            Plugin.AddVariant(loader, loc.special, Def);

            BuildProjectile();
        }

        static void BuildProjectile()
        {
            var src = Plugin.Load<GameObject>("RoR2/Base/Loader/LoaderPylon.prefab");
            if (!src) { Plugin.Log.LogError("Loader pylon projectile not found, Launch Pylon has no projectile."); return; }

            Projectile = PrefabAPI.InstantiateClone(src, "LaunchPylon", true);

            // Drop the pylon's own floating/zapping behaviours; the pad drives itself.
            // Components depend on each other (e.g. the beam controller needs ProjectileDamage), so remove dependents first.
            foreach (var c in Projectile.GetComponents<MonoBehaviour>())
                if (c && c.GetType().Namespace == "RoR2.Projectile" && c.GetType() != typeof(ProjectileController)
                    && c.GetType() != typeof(ProjectileDamage) && c.GetType() != typeof(ProjectileNetworkTransform))
                    Object.DestroyImmediate(c);

            // Same model as the pylon, upside down. The flip is on the visual only, so the pad itself stays level.
            var pc = Projectile.GetComponent<ProjectileController>();
            var ghostSrc = (pc && pc.ghostPrefab) ? pc.ghostPrefab : Plugin.Load<GameObject>("RoR2/Base/Loader/LoaderPylonGhost.prefab");
            if (pc && ghostSrc)
            {
                var ghost = PrefabAPI.InstantiateClone(ghostSrc, "LaunchPylonGhost", false);
                foreach (Transform child in ghost.transform)
                    if (child.GetComponentInChildren<Renderer>(true))
                        child.localRotation = Quaternion.Euler(180f, 0f, 0f) * child.localRotation;
                pc.ghostPrefab = ghost;
            }

            Projectile.AddComponent<LaunchPad>();
            ContentAddition.AddProjectile(Projectile);
        }
    }

    // Same throw animation as the Loader's own pylon throw (the sound name is not known, so none is played).
    public class ThrowLaunchPylonState : BaseState
    {
        float duration, fireTime; bool fired;

        public override void OnEnter()
        {
            base.OnEnter();
            duration = 0.6f / attackSpeedStat;
            fireTime = 0.3f * duration;
            StartAimMode(2f, false);
            // The exact animation name is not among the game's string literals, so use the first state the Loader's animator really has.
            var anim = GetModelAnimator();
            if (anim)
                foreach (var n in new[] { "ThrowPylon", "Throw1", "FireGauntletRight" })
                    if (anim.HasState(anim.GetLayerIndex("Gesture, Override"), Animator.StringToHash(n)))
                    { PlayAnimation("Gesture, Override", n, "Throw.playbackRate", duration); break; }
        }

        public override void FixedUpdate()
        {
            base.FixedUpdate();
            if (!fired && fixedAge >= fireTime) { fired = true; Fire(); }
            if (fixedAge >= duration && isAuthority) outer.SetNextStateToMain();
        }

        void Fire()
        {
            if (!isAuthority || !LaunchPylonSkill.Projectile) return;
            Ray aim = GetAimRay();
            ProjectileManager.instance.FireProjectile(LaunchPylonSkill.Projectile, aim.origin,
                Util.QuaternionSafeLookRotation(aim.direction), gameObject, 0f, 0f, false);
        }

        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.PrioritySkill;
    }

    // Server-side. Flies in an arc, lands on the ground, then launches friendly bodies that step on it.
    public class LaunchPad : MonoBehaviour
    {
        ProjectileController pc;
        Rigidbody rb;
        Vector3 velocity;
        bool landed;
        float age;
        readonly Dictionary<CharacterBody, float> lastLaunch = new Dictionary<CharacterBody, float>();
        GameObject impactEffect;

        void Start()
        {
            pc = GetComponent<ProjectileController>();
            rb = GetComponent<Rigidbody>();
            if (rb) { rb.isKinematic = true; rb.useGravity = false; }
            velocity = transform.forward * LaunchPylonSkill.ThrowSpeed;
            impactEffect = Plugin.Load<GameObject>("RoR2/Base/Lightning/LightningStrikeImpact.prefab");
        }

        void FixedUpdate()
        {
            if (!NetworkServer.active) return;
            float dt = Time.fixedDeltaTime;
            age += dt;
            if (age > LaunchPylonSkill.PadLifetime + 5f || (landed && age > LaunchPylonSkill.PadLifetime)) { Destroy(gameObject); return; }

            if (!landed) Fly(dt); else Pulse();
        }

        void Fly(float dt)
        {
            velocity += Physics.gravity * dt;
            Vector3 pos = transform.position, step = velocity * dt;
            if (Physics.Raycast(pos, step.normalized, out var hit, step.magnitude + 0.3f, LayerIndex.world.mask, QueryTriggerInteraction.Ignore))
            {
                landed = true;
                age = 0f;                                          // the pad's 20s starts when it lands
                Move(hit.point);
                transform.rotation = Quaternion.FromToRotation(Vector3.up, hit.normal);   // stands on the surface
            }
            else Move(pos + step);
        }

        // Launch every friendly body standing on the pad.
        void Pulse()
        {
            var owner = pc ? pc.owner : null;
            var teamFilter = GetComponent<TeamFilter>();
            TeamIndex team = teamFilter ? teamFilter.teamIndex : TeamIndex.Player;

            foreach (var tc in TeamComponent.GetTeamMembers(team))
            {
                var body = tc.body;
                if (!body || !body.healthComponent || !body.healthComponent.alive) continue;
                Vector3 d = body.footPosition - transform.position;
                if (new Vector2(d.x, d.z).magnitude > LaunchPylonSkill.PadRadius || d.y < -1f || d.y > 2.5f) continue;
                if (lastLaunch.TryGetValue(body, out float t) && Time.time - t < LaunchPylonSkill.PerBodyDelay) continue;
                lastLaunch[body] = Time.time;
                Launch(body);
            }
        }

        void Launch(CharacterBody body)
        {
            var motor = body.characterMotor;
            if (!motor) return;   // only ground-walking bodies are launched

            // Speed needed to reach the target height under the game's gravity, minus any current vertical speed.
            float g = Mathf.Abs(Physics.gravity.y);
            float wanted = Mathf.Sqrt(2f * g * LaunchPylonSkill.LaunchHeight);
            float dv = wanted - motor.velocity.y;
            body.healthComponent.TakeDamageForce(Vector3.up * dv * motor.mass, true, true);

            if (impactEffect)
                EffectManager.SpawnEffect(impactEffect, new EffectData { origin = body.footPosition, scale = 2f }, true);
        }

        void Move(Vector3 p)
        {
            if (rb) rb.MovePosition(p); else transform.position = p;
        }
    }
}
