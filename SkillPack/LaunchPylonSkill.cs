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

            // Keep the pylon's own projectile physics (it is thrown and then floats in mid-air, like the real one).
            // Only the lightning-beam attack on enemies is removed.
            foreach (var c in Projectile.GetComponents<MonoBehaviour>())
                if (c && c.GetType().Name == "ProjectileProximityBeamController") Object.DestroyImmediate(c);
            var simple = Projectile.GetComponent<ProjectileSimple>();
            if (simple) simple.lifetime = PadLifetime;

            // Find which end of the model glows (where its particles and lights sit), so it can be turned glow-side up.
            var pc = Projectile.GetComponent<ProjectileController>();
            var ghostSrc = (pc && pc.ghostPrefab) ? pc.ghostPrefab : Plugin.Load<GameObject>("RoR2/Base/Loader/LoaderPylonGhost.prefab");
            if (ghostSrc)
            {
                var probe = Object.Instantiate(ghostSrc);
                probe.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                Vector3 glow = Vector3.zero; int n = 0;
                foreach (var ps in probe.GetComponentsInChildren<ParticleSystem>(true)) { glow += ps.transform.position; n++; }
                foreach (var l in probe.GetComponentsInChildren<Light>(true)) { glow += l.transform.position; n++; }
                Vector3 body = Vector3.zero; int m = 0;
                foreach (var r in probe.GetComponentsInChildren<MeshRenderer>(true)) { body += r.bounds.center; m++; }
                if (n > 0 && m > 0) { var d = glow / n - body / m; if (d.magnitude > 0.01f) GlowLocal = d.normalized; }
                Object.Destroy(probe);
                Plugin.Log.LogInfo("Launch Pylon glow direction (model space): " + GlowLocal);
            }

            Projectile.AddComponent<LaunchPad>();
            ContentAddition.AddProjectile(Projectile);
        }

        public static Vector3 GlowLocal = Vector3.down;   // the stock model's glowing side is its bottom (detection failed in testing, so the fallback is explicit)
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
            if (!string.IsNullOrEmpty(EntityStates.Loader.ThrowPylon.soundString)) Util.PlaySound(EntityStates.Loader.ThrowPylon.soundString, gameObject);
            if (EntityStates.Loader.ThrowPylon.muzzleflashObject)
                EffectManager.SimpleMuzzleFlash(EntityStates.Loader.ThrowPylon.muzzleflashObject, gameObject, EntityStates.Loader.ThrowPylon.muzzleString, false);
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

    // Server-side. The pylon flies and floats on its own physics; this turns it glow-side up (or away from the
    // closest surface within 15m) and launches friendly bodies that touch it.
    public class LaunchPad : MonoBehaviour
    {
        const float SurfaceRange = 15f;
        ProjectileController pc;
        float age, orientTimer;
        readonly Dictionary<CharacterBody, float> lastLaunch = new Dictionary<CharacterBody, float>();
        GameObject impactEffect;
        Vector3 facing = Vector3.up;   // the way the glowing side points: away from the closest surface

        void Start()
        {
            pc = GetComponent<ProjectileController>();
            impactEffect = Plugin.Load<GameObject>("RoR2/Base/Lightning/LightningStrikeImpact.prefab");
        }

        void FixedUpdate()
        {
            if (!NetworkServer.active) return;
            age += Time.fixedDeltaTime;
            if (age > LaunchPylonSkill.PadLifetime) { Destroy(gameObject); return; }

            orientTimer -= Time.fixedDeltaTime;
            if (orientTimer <= 0f) { orientTimer = 0.25f; Orient(); }
            if (age > 0.3f) Pulse();
        }

        // Glow side points away from the closest surface within 15m; with none that close, straight up.
        void Orient()
        {
            Vector3 up = Vector3.up;
            float best = SurfaceRange;
            foreach (var d in new[] { Vector3.down, Vector3.up, Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
                if (Physics.Raycast(transform.position, d, out var hit, SurfaceRange, LayerIndex.world.mask, QueryTriggerInteraction.Ignore) && hit.distance < best)
                { best = hit.distance; up = hit.normal; }
            facing = up;
            var q = Quaternion.FromToRotation(LaunchPylonSkill.GlowLocal, up);
            transform.rotation = q;
            var rb = GetComponent<Rigidbody>();
            if (rb) rb.rotation = q;
        }

        // Launch every friendly body that touches the pylon.
        void Pulse()
        {
            var teamFilter = GetComponent<TeamFilter>();
            TeamIndex team = teamFilter ? teamFilter.teamIndex : TeamIndex.Player;
            foreach (var tc in TeamComponent.GetTeamMembers(team))
            {
                var body = tc.body;
                if (!body || !body.healthComponent || !body.healthComponent.alive) continue;
                if ((body.corePosition - transform.position).magnitude > LaunchPylonSkill.PadRadius) continue;
                if (Vector3.Dot(body.footPosition - transform.position, facing) < -0.2f) continue;   // only the launching (underside) face bounces and shocks
                if (lastLaunch.TryGetValue(body, out float t) && Time.time - t < LaunchPylonSkill.PerBodyDelay) continue;
                lastLaunch[body] = Time.time;
                Launch(body);
            }
        }

        void Launch(CharacterBody body)
        {
            var motor = body.characterMotor;
            if (!motor) return;   // only ground-walking bodies are launched

            // Speed needed to reach the target height under the game's gravity. Air control stays on (last argument
            // false), so the player can steer freely instead of being locked to a path.
            float g = Mathf.Abs(Physics.gravity.y);
            float wanted = Mathf.Sqrt(2f * g * LaunchPylonSkill.LaunchHeight);
            Vector3 dv = facing.normalized * wanted - motor.velocity;   // launch along where the pad faces (away from a wall)
            body.healthComponent.TakeDamageForce(dv * motor.mass, true, false);

            if (impactEffect)
                EffectManager.SpawnEffect(impactEffect, new EffectData { origin = body.footPosition, scale = 2f }, true);
            Shock(body);
        }

        // Each bounce also shocks every enemy near the pylon once: not major damage, but enough to notice.
        void Shock(CharacterBody bouncer)
        {
            var ownerGo = pc ? pc.owner : null;
            var ownerBody = ownerGo ? ownerGo.GetComponent<CharacterBody>() : bouncer;
            if (!ownerBody) return;
            foreach (var hc in Kit.Enemies(ownerGo ? ownerGo : bouncer.gameObject, transform.position, 25f))
            {
                // directional, like the alt Gauntlet: only enemies in the cone the pad faces get shocked
                if (!hc || !hc.body) continue;
                if (Vector3.Angle(facing, hc.body.corePosition - transform.position) > 65f) continue;
                Kit.Hit(hc, ownerGo ? ownerGo : bouncer.gameObject, ownerBody.damage * 2.5f, Vector3.zero, DamageType.Shock5s, 0.5f);
                if (impactEffect && hc && hc.body)
                    EffectManager.SpawnEffect(impactEffect, new EffectData { origin = hc.body.corePosition, scale = 1f }, true);
            }
        }
    }
}
