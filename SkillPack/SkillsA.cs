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
    // ---------------------------------------------------------------- Captain
    public static class CaptainKit
    {
        public static GameObject MiniGrenade, MiniGhost;
        public static SkillDef ConfirmDef;

        public static Color BlackOrange(Color c)
        {
            Color.RGBToHSV(c, out _, out float s, out float v);
            if (v > 0.85f || (v > 0.55f && s > 0.3f)) return new Color(1f, 0.4f, 0.05f, c.a);
            return new Color(0.05f, 0.05f, 0.05f, c.a);
        }

        // Black body; only the emissive parts glow orange.
        public static void BlackBomb(GameObject go)
        {
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials; var cp = new Material[mats.Length];
                for (int i = 0; i < mats.Length; i++)
                {
                    if (!mats[i]) continue;
                    cp[i] = new Material(mats[i]);
                    foreach (var p in new[] { "_Color", "_TintColor" }) if (cp[i].HasProperty(p)) { var c = cp[i].GetColor(p); cp[i].SetColor(p, new Color(0.03f, 0.03f, 0.03f, c.a)); }
                    if (cp[i].HasProperty("_EmColor")) cp[i].SetColor("_EmColor", new Color(1f, 0.35f, 0.05f, 1f));
                    if (cp[i].HasProperty("_EmPower")) cp[i].SetFloat("_EmPower", Mathf.Max(1f, cp[i].GetFloat("_EmPower")));
                }
                r.sharedMaterials = cp;
            }
            foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true)) { var m = ps.main; m.startColor = new Color(1f, 0.4f, 0.05f, 1f); }
            foreach (var l in go.GetComponentsInChildren<Light>(true)) l.color = new Color(1f, 0.4f, 0.1f);
        }

        public static void Register()
        {
            var downpour = Kit.Reg("RoR2/Base/Captain/CaptainBody.prefab", "utility", "CaptainDownpour", "Downpour",
                "Call a barrage from your ship. <style=cIsUtility>Hold the primary button to aim</style> the approximate zone, release to fire. 20 heavy shells fall at random spots in it, each dealing " +
                "<style=cIsDamage>600% damage</style> to enemies and <style=cIsHealth>15% max health</style> to every player caught in them.",
                typeof(DownpourSetupState), 60f, "RoR2/Base/Captain/CallAirstrikeAlt.asset");
            var lob = Kit.Reg("RoR2/Base/Captain/CaptainBody.prefab", "primary", "CaptainLobGrenade", "Mini Grenade",
                "Lob a small grenade for <style=cIsDamage>450% damage</style> in an area. <style=cIsUtility>Hold to throw it faster</style>.",
                typeof(LobGrenadeState), 0.7f, "RoR2/Base/Captain/CaptainShotgun.asset");

            Kit.Try("Captain icons", () =>
            {
                var ic = IconKit.Of("RoR2/Base/Captain/CallAirstrike.asset", IconKit.LightYellow);
                if (ic && downpour != null) downpour.icon = ic;
                var ic2 = IconKit.Of("RoR2/Base/Engi/EngiBodyFireGrenade.asset", IconKit.BlackRedYellow);
                if (ic2 && lob != null) lob.icon = ic2;
            });

            // Confirm skill that temporarily replaces the primary while aiming (a copy of the stock Diablo Strike one).
            Kit.Try("Downpour confirm", () =>
            {
                var stock = Plugin.Load<SkillDef>("RoR2/Base/Captain/CallAirstrikeAlt.asset");
                if (!stock) return;
                ConfirmDef = Object.Instantiate(stock);
                ((Object)ConfirmDef).name = "DownpourConfirm"; ConfirmDef.skillName = "DownpourConfirm";
                ConfirmDef.activationState = new SerializableEntityStateType(typeof(DownpourAimState));
                ConfirmDef.baseRechargeInterval = 0f; ConfirmDef.baseMaxStock = 1;
                ContentAddition.AddSkillDef(ConfirmDef);
                ContentAddition.AddEntityState(typeof(DownpourAimState), out _);
            });

            var src = Plugin.Load<GameObject>("RoR2/Base/Engi/EngiGrenadeProjectile.prefab");
            if (src)
            {
                MiniGrenade = PrefabAPI.InstantiateClone(src, "CaptainMiniGrenade", true);
                var pc = MiniGrenade.GetComponent<ProjectileController>();
                if (pc && pc.ghostPrefab)
                {
                    var g = PrefabAPI.InstantiateClone(pc.ghostPrefab, "CaptainMiniGrenadeGhost", false);
                    g.transform.localScale *= 0.4f;
                    BlackBomb(g);
                    // the Engineer grenade ghost carries its own radius ring; drop it so only one range shows
                    foreach (var t in g.GetComponentsInChildren<Transform>(true))
                    {
                        if (t == g.transform) continue;
                        string n = t.name.ToLower();
                        if (n.Contains("indicator") || n.Contains("area") || n.Contains("radius") || n.Contains("range")) Object.Destroy(t.gameObject);
                    }
                    pc.ghostPrefab = g;
                    MiniGhost = g;
                }
                var ex = MiniGrenade.GetComponent<ProjectileImpactExplosion>();
                if (ex)
                {
                    ex.blastRadius = 6f; ex.blastDamageCoefficient = 1f;
                    ex.destroyOnWorld = true; ex.destroyOnEnemy = true; ex.lifetime = 3f;   // shot straight: bursts on whatever it hits
                    var cg = Plugin.Load<GameObject>("RoR2/Base/Commando/CommandoGrenadeProjectile.prefab");
                    var cgx = cg ? cg.GetComponent<ProjectileImpactExplosion>() : null;
                    if (cgx) { ex.impactEffect = cgx.impactEffect; ex.explosionEffect = cgx.explosionEffect; }   // fiery only, replacing the green one
                }
                var mrb = MiniGrenade.GetComponent<Rigidbody>();
                if (mrb) mrb.useGravity = false;   // flies straight like a shot, not a lob
                MiniGrenade.transform.localScale *= 0.5f;
                ContentAddition.AddProjectile(MiniGrenade);
            }
            SkillOps.Add("downpour", (o, a, b, f1, f2, t) => Plugin.Instance.StartCoroutine(Downpour(o, a)));
        }

        static IEnumerator Downpour(GameObject owner, Vector3 c)
        {
            var proj = Plugin.Load<GameObject>("RoR2/Base/Captain/CaptainAirstrikeProjectile1.prefab");
            var body = owner ? owner.GetComponent<CharacterBody>() : null;
            if (!proj || !body) yield break;
            var pie = proj.GetComponent<ProjectileImpactExplosion>();
            float delay = pie ? Mathf.Max(0.5f, pie.lifetime) : 2f;
            float rad = pie && pie.blastRadius > 0f ? pie.blastRadius : 10f;
            for (int i = 0; i < 19; i++)
            {
                var o = Random.insideUnitCircle * 22f;
                var p = c + new Vector3(o.x, 0f, o.y);
                if (Physics.Raycast(p + Vector3.up * 40f, Vector3.down, out var h, 90f, LayerIndex.world.mask)) p = h.point;
                ProjectileManager.instance.FireProjectile(proj, p, Quaternion.identity, owner, body.damage * 6f, 0f, body.RollCrit());
                Plugin.Instance.StartCoroutine(PlayerHit(owner, p, rad, delay));
                yield return new WaitForSeconds(Random.Range(0.2f, 0.5f));
            }
        }

        static IEnumerator PlayerHit(GameObject owner, Vector3 p, float rad, float delay)
        {
            yield return new WaitForSeconds(delay);
            var list = new List<CharacterBody>(CharacterBody.readOnlyInstancesList);
            foreach (var b in list)
            {
                if (!b || !b.isPlayerControlled || !b.healthComponent || !b.healthComponent.alive) continue;
                if (Vector3.Distance(b.corePosition, p) > rad) continue;
                b.healthComponent.TakeDamage(new DamageInfo
                {
                    attacker = owner, inflictor = owner, damage = b.healthComponent.fullCombinedHealth * 0.15f,
                    position = b.corePosition, procCoefficient = 0f, damageType = DamageType.BypassArmor, damageColorIndex = DamageColorIndex.Default
                });
            }
        }

        public static void CopyConfig(object dst, System.Type srcType)
        {
            var tmpl = EntityStateCatalog.InstantiateState(srcType);
            if (tmpl == null) return;
            const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly;
            for (var t = srcType; t != null && t != typeof(EntityState) && t != typeof(BaseState) && t != typeof(BaseSkillState); t = t.BaseType)
                foreach (var f in t.GetFields(F))
                {
                    if (f.IsStatic || f.IsInitOnly) continue;
                    try { f.SetValue(dst, f.GetValue(tmpl)); } catch { }
                }
        }
    }

    // Pressing the utility replaces the primary with the aim/confirm skill, like the stock airstrikes.
    public class DownpourSetupState : KState
    {
        public static DownpourSetupState Current;
        GenericSkill primary; bool unset;
        public void Cleanup()
        {
            if (unset) return;
            unset = true;
            if (primary && CaptainKit.ConfirmDef) primary.UnsetSkillOverride(this, CaptainKit.ConfirmDef, GenericSkill.SkillOverridePriority.Contextual);
        }
        public override void OnEnter()
        {
            base.OnEnter();
            primary = skillLocator ? skillLocator.primary : null;
            Current = this;
            if (primary && CaptainKit.ConfirmDef) primary.SetSkillOverride(this, CaptainKit.ConfirmDef, GenericSkill.SkillOverridePriority.Contextual);
            TryPlay(new[] { "Gesture, Override" }, new[] { "PrepAirstrike" }, 0.3f);
        }
        public override void FixedUpdate()
        {
            base.FixedUpdate();
            if (isAuthority && fixedAge > 0.25f && inputBank.skill3.justPressed)
            {
                if (activatorSkillSlot) activatorSkillSlot.AddOneStock();
                outer.SetNextStateToMain();
            }
        }
        public override void OnExit()
        {
            Cleanup();
            if (Current == this) Current = null;
            base.OnExit();
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.PrioritySkill;
    }

    // The aiming state: the stock Diablo Strike aim UI (area preview) at the barrage radius.
    public class DownpourAimState : EntityStates.Captain.Weapon.CallAirstrikeAlt
    {
        public const float Radius = 22f;
        public override void OnEnter()
        {
            CaptainKit.CopyConfig(this, typeof(EntityStates.Captain.Weapon.CallAirstrikeAlt));
            airstrikeRadius = Radius;
            endpointVisualizerRadiusScale = Radius;
            base.OnEnter();
            if (endpointVisualizerTransform) endpointVisualizerTransform.localScale = Vector3.one * Radius;
        }
        public override void OnExit()
        {
            base.OnExit();
            if (DownpourSetupState.Current != null) DownpourSetupState.Current.Cleanup();   // always hand the primary button back
        }
        public override void ModifyProjectile(ref FireProjectileInfo info)
        {
            base.ModifyProjectile(ref info);
            var shell = Plugin.Load<GameObject>("RoR2/Base/Captain/CaptainAirstrikeProjectile1.prefab");
            if (shell) { info.projectilePrefab = shell; info.damage = damageStat * 6f; }
            SkillOps.Send(gameObject, "downpour", info.position, Vector3.zero, 0f, 0f, null);
        }
    }

    public class LobGrenadeState : KState
    {
        bool fired; GameObject held, chargeVfx; Vector3 heldBase; Light glow;
        RoR2.UI.CrosshairUtils.OverrideRequest crosshairReq;
        public override void OnEnter()
        {
            base.OnEnter();
            StartAimMode(1f, false);
            // the Captain raises his gun to aim, using the shotgun's own charge animation, vfx and reticle
            if (!PlayEsc("RoR2/Base/Captain/EntityStates.Captain.Weapon.ChargeCaptainShotgun.asset", "ChargeCaptainShotgun", 1f))
                TryPlay(new[] { "Gesture, Additive", "Gesture, Override" }, new[] { "ChargeCaptainShotgun", "PrepAirstrike" }, 1f);
            try
            {
                var ch = Plugin.Load<GameObject>("RoR2/Base/Captain/CaptainCrosshair.prefab");
                if (ch && characterBody) crosshairReq = RoR2.UI.CrosshairUtils.RequestOverrideForBody(characterBody, ch, RoR2.UI.CrosshairUtils.OverridePriority.Skill);
                var vfx = Plugin.StaticOf<GameObject>("EntityStates.Captain.Weapon.ChargeCaptainShotgun", "chargeupVfxPrefab");
                var gm = Muz("MuzzleGun", "MuzzleShotgun");
                if (vfx && gm) chargeVfx = Object.Instantiate(vfx, gm.position, gm.rotation, gm);
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Mini Grenade reticle/vfx: " + e.Message); }
            var g = CaptainKit.MiniGhost;
            var m = Muz("MuzzleGun", "MuzzleShotgun", "MuzzleRight", "HandR");
            if (g)
            {
                held = Object.Instantiate(g, m ? m : transform);
                foreach (var c in held.GetComponentsInChildren<ProjectileGhostController>(true)) Object.Destroy(c);
                held.transform.localPosition = Vector3.zero; held.transform.localRotation = Quaternion.identity;
                heldBase = g.transform.localScale;
                var l = new GameObject("GrenadeGlow"); l.transform.SetParent(held.transform, false);
                glow = l.AddComponent<Light>(); glow.color = new Color(1f, 0.4f, 0.1f); glow.range = 4f; glow.intensity = 0.3f;
            }
        }
        public override void FixedUpdate()
        {
            base.FixedUpdate();
            float c = Mathf.Clamp01(fixedAge / 1f);
            StartAimMode(0.5f, false);                              // keep the body turned toward the aim while charging
            if (characterBody) characterBody.SetSpreadBloom(1f - c, false);   // the reticle tightens as the throw charges
            if (held)
            {
                held.transform.localScale = heldBase * Mathf.Lerp(0.7f, 1.8f, c) * (1f + 0.08f * Mathf.Sin(fixedAge * 25f));
                if (glow) glow.intensity = Mathf.Lerp(0.3f, 3f, c);
            }
            if (!isAuthority || fired) return;
            if (!inputBank.skill1.down || fixedAge >= 1f)
            {
                fired = true;
                var ray = GetAimRay();
                // from the gun's muzzle, aimed at whatever the reticle is on
                var mz = Muz("MuzzleGun", "MuzzleShotgun", "MuzzleRight", "HandR");
                Vector3 from = mz ? mz.position : ray.origin;
                Vector3 target = Physics.Raycast(ray, out var ah, 300f, LayerIndex.CommonMasks.bullet, QueryTriggerInteraction.Ignore) ? ah.point : ray.origin + ray.direction * 300f;
                Vector3 dirShot = (target - from).normalized;
                if (Vector3.Dot(dirShot, ray.direction) < 0.5f) dirShot = ray.direction;
                var rot = Util.QuaternionSafeLookRotation(dirShot);
                if (CaptainKit.MiniGrenade)
                    ProjectileManager.instance.FireProjectile(CaptainKit.MiniGrenade, from, rot, gameObject, damageStat * 4.5f, 300f, RollCrit(),
                        DamageColorIndex.Default, null, Mathf.Lerp(110f, 170f, c));
                TryPlay(new[] { "Gesture, Override", "Gesture, Additive" }, new[] { "FireCaptainShotgun", "FireShotgun" }, 0.3f);
                outer.SetNextStateToMain();
            }
        }
        public override void OnExit()
        {
            if (held) Object.Destroy(held);
            if (chargeVfx) Object.Destroy(chargeVfx);
            crosshairReq?.Dispose();
            base.OnExit();
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Skill;
    }

    // ---------------------------------------------------------------- Huntress
    public static class HuntressKit
    {
        public static GameObject Missile, Photon, VelocityArrow;

        public static void Register()
        {
            const string body = "RoR2/Base/Huntress/HuntressBody.prefab";
            var velDef = Kit.Reg(body, "utility", "HuntressVelocity", "Velocity",
                "Shoot a fast arrow. When it hits an enemy or a surface, you <style=cIsUtility>teleport to where it landed</style>.",
                typeof(VelocityState), 10f, "RoR2/Base/Huntress/HuntressBodyBlink.asset", "Body", false);
            Kit.Reg(body, "primary", "HuntressPhotonStar", "Photon Star",
                "Fire a fast phase projectile that pierces for <style=cIsDamage>200% damage</style>. Fires slowly.",
                typeof(PhotonStarState), 0.9f, "RoR2/Base/Commando/CommandoBodyFireFMJ.asset", "Weapon", true, false);

            Kit.Try("Huntress icons", () =>
            {
                string threeShot = "Skills.Huntress.Snipe.asset";
                var shot = Plugin.Load<SkillDef>("RoR2/Base/Huntress/Skills.Huntress.Snipe.asset");
                var shotIcon = shot ? shot.icon : Plugin.IconOf("RoR2/Base/Huntress/HuntressBodyArrowRain.asset");
                var blink = Plugin.IconOf("RoR2/Base/Huntress/HuntressBodyBlink.asset");
                if (shotIcon && blink && velDef != null) velDef.icon = IconKit.Split(blink, shotIcon);
            });
            var src = Plugin.Load<GameObject>("RoR2/Base/Commando/CommandoGrenadeProjectile.prefab");
            if (src)
            {
                Missile = PrefabAPI.InstantiateClone(src, "LessLethalMissile", true);
                var ex = Missile.GetComponent<ProjectileImpactExplosion>();
                if (ex) Object.DestroyImmediate(ex);
                var simple = Missile.GetComponent<ProjectileSimple>();
                if (simple) { simple.lifetime = 10f; simple.updateAfterFiring = false; simple.enableVelocityOverLifetime = false; }
                var rb = Missile.GetComponent<Rigidbody>();
                if (rb) { rb.useGravity = true; rb.collisionDetectionMode = CollisionDetectionMode.Continuous; }
                var mat = new PhysicMaterial("MissileBounce") { bounciness = 0.65f, bounceCombine = PhysicMaterialCombine.Maximum, dynamicFriction = 0.4f, staticFriction = 0.4f };
                foreach (var col in Missile.GetComponentsInChildren<Collider>()) col.sharedMaterial = mat;
                var pc = Missile.GetComponent<ProjectileController>();
                if (pc && pc.ghostPrefab)
                {
                    var g = PrefabAPI.InstantiateClone(pc.ghostPrefab, "LessLethalMissileGhost", false);
                    g.transform.localScale *= 2f;
                    pc.ghostPrefab = g;
                }
                Missile.AddComponent<MissileBounce>();
                ContentAddition.AddProjectile(Missile);
            }

            var syr = Plugin.Load<GameObject>("RoR2/Base/Treebot/SyringeProjectile.prefab");
            if (syr)
            {
                VelocityArrow = PrefabAPI.InstantiateClone(syr, "VelocityArrow", true);
                var vs = VelocityArrow.GetComponent<ProjectileSimple>();
                if (vs) { vs.lifetime = 2.5f; vs.desiredForwardSpeed = 130f; }
                VelocityArrow.AddComponent<VelocityTeleport>();
                ContentAddition.AddProjectile(VelocityArrow);
            }
            var fmj = Plugin.Load<GameObject>("RoR2/Base/Commando/FMJRamping.prefab");
            if (fmj)
            {
                Photon = PrefabAPI.InstantiateClone(fmj, "PhotonStar", true);
                var s = Photon.GetComponent<ProjectileSimple>();
                if (s) s.desiredForwardSpeed = 140f;
                ContentAddition.AddProjectile(Photon);
            }
            SkillOps.Add("invuln", (o, a, b, f1, f2, t) =>
            {
                var cb = o.GetComponent<CharacterBody>();
                if (cb) cb.AddTimedBuff(RoR2Content.Buffs.HiddenInvincibility, f1);
            });
        }
    }

    public class MissileBounce : MonoBehaviour
    {
        int n; float last;
        void OnCollisionEnter(Collision c)
        {
            if (!NetworkServer.active || Time.time - last < 0.15f) return;
            last = Time.time; n++;
            var pc = GetComponent<ProjectileController>();
            var pd = GetComponent<ProjectileDamage>();
            var tf = GetComponent<TeamFilter>();
            var pos = c.contactCount > 0 ? c.GetContact(0).point : transform.position;
            new BlastAttack
            {
                attacker = pc ? pc.owner : null, inflictor = gameObject, teamIndex = tf ? tf.teamIndex : TeamIndex.None, position = pos,
                radius = 9f, baseDamage = pd ? pd.damage : 10f, baseForce = 800f, crit = pd && pd.crit,
                falloffModel = BlastAttack.FalloffModel.None, procCoefficient = 1f, attackerFiltering = AttackerFiltering.NeverHitSelf,
                damageColorIndex = DamageColorIndex.Default
            }.Fire();
            Kit.Fx("RoR2/Base/Common/VFX/OmniExplosionVFXQuick.prefab", pos, 4f);
            if (n >= 3) Destroy(gameObject);
        }
    }

    public class FireMissileState : KState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            StartAimMode(0.6f, false);
            TryPlay(new[] { "Gesture, Override" }, new[] { "FireArrow", "FireSeekingArrow" }, 0.5f);
            if (isAuthority && HuntressKit.Missile)
            {
                var ray = GetAimRay();
                var rot = Util.QuaternionSafeLookRotation(ray.direction + Vector3.up * 0.12f);
                ProjectileManager.instance.FireProjectile(HuntressKit.Missile, ray.origin, rot, gameObject, damageStat * 4f, 800f, RollCrit(),
                    DamageColorIndex.Default, null, 55f);
            }
        }
        public override void FixedUpdate() { base.FixedUpdate(); if (isAuthority && fixedAge >= 0.5f) outer.SetNextStateToMain(); }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Skill;
    }

    public class PhotonStarState : KState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            StartAimMode(0.5f, false);
            TryPlay(new[] { "Gesture, Override" }, new[] { "FireArrow", "FireSeekingArrow" }, 0.6f);
            if (isAuthority && HuntressKit.Photon)
            {
                var ray = GetAimRay();
                ProjectileManager.instance.FireProjectile(HuntressKit.Photon, ray.origin, Util.QuaternionSafeLookRotation(ray.direction), gameObject,
                    damageStat * 2f, 300f, RollCrit());
            }
        }
        public override void FixedUpdate() { base.FixedUpdate(); if (isAuthority && fixedAge >= 0.6f) outer.SetNextStateToMain(); }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Skill;
    }

    public class VelocityState : KState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            StartAimMode(0.6f, false);
            TryPlay(new[] { "Gesture, Override" }, new[] { "FireArrow", "FireSeekingArrow" }, 0.5f);
            if (isAuthority && HuntressKit.VelocityArrow)
            {
                var ray = GetAimRay();
                ProjectileManager.instance.FireProjectile(HuntressKit.VelocityArrow, ray.origin, Util.QuaternionSafeLookRotation(ray.direction), gameObject,
                    damageStat * 1f, 0f, false, DamageColorIndex.Default, null, 130f);
            }
        }
        public override void FixedUpdate() { base.FixedUpdate(); if (isAuthority && fixedAge >= 0.4f) outer.SetNextStateToMain(); }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Skill;
    }

    // Teleports the shooter to where the arrow lands (not if it simply times out).
    public class VelocityTeleport : MonoBehaviour
    {
        bool quitting;
        void OnApplicationQuit() { quitting = true; }
        void OnDestroy()
        {
            if (quitting || !NetworkServer.active) return;
            var pc = GetComponent<ProjectileController>();
            var simple = GetComponent<ProjectileSimple>();
            if (!pc || !pc.owner) return;
            if (simple && simple.stopwatch >= simple.lifetime - 0.1f) return;
            var body = pc.owner.GetComponent<CharacterBody>();
            if (!body || !body.healthComponent || !body.healthComponent.alive) return;
            // Out-of-bounds / edge deaths: the arrow must have actually struck a surface or enemy, and there must be ground under the landing spot.
            if (!Physics.CheckSphere(transform.position, 2.5f, LayerIndex.world.mask | LayerIndex.entityPrecise.mask, QueryTriggerInteraction.Ignore)) return;
            Vector3 dir = transform.forward;
            Vector3 dest = transform.position - dir * 1.2f + Vector3.up * 0.3f;
            if (!Physics.Raycast(dest + Vector3.up * 1f, Vector3.down, 150f, LayerIndex.world.mask)) return;
            Kit.Fx("RoR2/Base/Huntress/HuntressBlinkEffect.prefab", body.corePosition, 1f);
            TeleportHelper.TeleportGameObject(pc.owner, dest);
            Kit.Fx("RoR2/Base/Huntress/HuntressBlinkEffect.prefab", dest, 1f);
        }
    }

    // ---------------------------------------------------------------- Mercenary
    public static class MercKit
    {
        public static void Register()
        {
            Kit.Reg("RoR2/Base/Merc/MercBody.prefab", "special", "MercPhantomBody", "Phantom Body",
                "Send a phantom that <style=cIsUtility>bounces from enemy to enemy</style> like Blinding Assault, up to 6 times, " +
                "slashing everything in its path for <style=cIsDamage>250% damage</style> each hop.",
                typeof(PhantomBodyState), 12f, "RoR2/Base/Merc/MercBodyAssaulter.asset");
            SkillOps.Add("phantom", (o, a, b, f1, f2, t) => Plugin.Instance.StartCoroutine(Phantom(o, a, b)));
        }

        // Like Blinding Assault: the phantom hops from enemy to enemy, slashing each one it lands on and everything on the way.
        static IEnumerator Phantom(GameObject owner, Vector3 pos, Vector3 dir)
        {
            var body = owner ? owner.GetComponent<CharacterBody>() : null;
            if (!body) yield break;
            var visited = new HashSet<HealthComponent>();
            HealthComponent last = null;
            for (int i = 0; i < 6; i++)
            {
                HealthComponent nearest = null; float best = 40f;
                foreach (var hc in Kit.Enemies(owner, pos, 40f))
                {
                    if (!hc || !hc.alive || visited.Contains(hc) || hc == last) continue;
                    float d = Vector3.Distance(pos, hc.body.corePosition);
                    if (d < best) { best = d; nearest = hc; }
                }
                if (!nearest && visited.Count > 0 && i < 6)   // everyone has been hit: start another lap, but never the same target twice in a row
                {
                    visited.Clear();
                    foreach (var hc in Kit.Enemies(owner, pos, 40f))
                    {
                        if (!hc || !hc.alive || hc == last) continue;
                        float d = Vector3.Distance(pos, hc.body.corePosition);
                        if (d < best) { best = d; nearest = hc; }
                    }
                }
                if (!nearest) break;
                visited.Add(nearest); last = nearest;
                Vector3 end = nearest.body.corePosition;
                Vector3 seg = end - pos;
                float len = seg.magnitude;
                Vector3 d2 = len > 0.1f ? seg / len : dir;
                // The dash itself: Blinding Assault's own dash effect streaks from one enemy to the next (local visual).
                var gp = Plugin.Load<GameObject>("RoR2/Base/Merc/MercAssaulterEffect.prefab");
                if (!gp) gp = Plugin.Load<GameObject>("RoR2/Base/Merc/EvisProjectileGhost.prefab");
                if (gp)
                {
                    var ph = Object.Instantiate(gp, pos, Util.QuaternionSafeLookRotation(d2));
                    foreach (var c in ph.GetComponentsInChildren<MonoBehaviour>(true)) if (c is VFXAttributes || c is ProjectileGhostController || c is EffectComponent || c is DestroyOnTimer) Object.Destroy(c);
                    foreach (var psr in ph.GetComponentsInChildren<ParticleSystem>(true)) { var mn = psr.main; mn.loop = true; psr.Play(); }
                    ph.AddComponent<PhantomGlide>().Go(pos, end, 0.14f);
                }
                var hit = new HashSet<HealthComponent>();
                foreach (var h in Physics.SphereCastAll(pos, 2f, d2, Mathf.Max(len, 0.1f), LayerIndex.entityPrecise.mask, QueryTriggerInteraction.Collide))
                {
                    var hb = h.collider.GetComponent<HurtBox>();
                    var hc = hb ? hb.healthComponent : null;
                    if (!hc || !hc.alive || !hit.Add(hc)) continue;
                    if (hc.body.teamComponent.teamIndex == body.teamComponent.teamIndex) continue;
                    Kit.Hit(hc, owner, body.damage * 2.5f, d2 * 300f);
                    Kit.Fx("RoR2/Base/Merc/OmniImpactVFXSlashMerc.prefab", hc.body.corePosition, 1f);
                }
                Kit.Fx("RoR2/Base/Merc/MercSwordSlash.prefab", end, 2f, Util.QuaternionSafeLookRotation(d2));
                dir = d2; pos = end;
                yield return new WaitForSeconds(0.14f);
            }
        }
    }

    public class PhantomBodyState : KState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            StartAimMode(0.5f, false);
            if (isAuthority)
            {
                var ray = GetAimRay();
                Op("phantom", characterBody.corePosition, ray.direction);
            }
        }
        public override void FixedUpdate() { base.FixedUpdate(); if (isAuthority && fixedAge >= 0.4f) outer.SetNextStateToMain(); }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Skill;
    }

    // ---------------------------------------------------------------- Loader: Grappling Harpoon
    public static class LoaderKit
    {
        public static Material Rope;
        public static RoR2.Skills.SkillDef Def;
        public static int ForcedFrame = -10;

        // With zero charges the skill can still be used to detonate lodged harpoons.
        static void CanExecutePostfix(RoR2.Skills.SkillDef __instance, GenericSkill skillSlot, ref bool __result)
        {
            if (__result || __instance != Def || !skillSlot || skillSlot.stock > 0) return;
            var body = skillSlot.characterBody;
            var mgr = body ? body.GetComponent<HarpoonManager>() : null;
            if (mgr != null && mgr.lodges.Count > 0) { __result = true; ForcedFrame = Time.frameCount; }
        }

        public static void Register()
        {
            Kit.Try("Harpoon zero-charge detonate", () =>
            {
                var m = typeof(RoR2.Skills.SkillDef).GetMethod("CanExecute", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                var hm = new HarmonyLib.Harmony("com.bloodfireeternal.skillpack.harpoondetonate");
                if (m != null) hm.Patch(m, postfix: new HarmonyLib.HarmonyMethod(typeof(LoaderKit).GetMethod(nameof(CanExecutePostfix), System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)));
            });
            var harpoon = Kit.Reg("RoR2/Base/Loader/LoaderBody.prefab", "secondary", "LoaderHarpoon", "Grappling Harpoon",
                "<style=cIsUtility>Tap</style> to fire a harpoon (range 110m) on a chain that lodges in enemies and surfaces. <style=cIsUtility>If it hits nothing it retracts and refunds the charge</style>. Holds 3 charges. <style=cIsUtility>Small enemies are dragged to you</style>; heavy enemies, bosses and surfaces " +
                "<style=cIsUtility>weakly drag you</style> instead. <style=cIsDamage>Hold to detach all harpoons</style>, striking each lodged enemy for <style=cIsDamage>200% damage</style> per harpoon.",
                typeof(FireHarpoonState), 8f, "RoR2/Base/Loader/FireHook.asset", "Weapon", true, true, 3);
            Def = harpoon;
            Kit.Try("Harpoon icon", () =>
            {
                var ic = IconKit.Of("RoR2/Base/Toolbot/ToolbotBodyFireSpear.asset", IconKit.ToLoaderBlue);
                if (ic && harpoon != null) harpoon.icon = ic;
            });
            var g = Plugin.Load<GameObject>("RoR2/Base/Loader/LoaderHookGhost.prefab");
            var lr = g ? g.GetComponentInChildren<LineRenderer>(true) : null;
            Rope = Plugin.Load<Material>("RoR2/Base/Toolbot/matRebarTrail.mat") ?? (lr ? lr.sharedMaterial : null);

            SkillOps.Add("harpoonpull", (o, a, b, f1, f2, t) =>
            {
                // Same idea as Loader's gauntlet hook: light targets are yanked straight to her at speed.
                var tb = t ? t.GetComponent<CharacterBody>() : null;
                if (!tb) return;
                Vector3 v = a.normalized * f1;
                var soh = tb.GetComponent<SetStateOnHurt>(); if (soh && soh.canBeStunned) soh.SetStun(0.25f);   // the AI stops fighting the pull, like a gauntlet grab
                if (f1 <= 0.01f)
                {
                    // arrived: stop dead like the gauntlet does, keep gravity
                    if (tb.characterMotor) { var cv = tb.characterMotor.velocity; tb.characterMotor.velocity = new Vector3(0f, Mathf.Min(cv.y, 0f), 0f); }
                    return;
                }
                if (tb.characterMotor) { tb.characterMotor.velocity = v; if (v.y > 1f) tb.characterMotor.Motor.ForceUnground(); }
                else if (tb.rigidbody) tb.rigidbody.velocity = v;
            });
            SkillOps.Add("harpoonhit", (o, a, b, f1, f2, t) =>
            {
                Kit.Blast(o, a, 7f, 3f, 600f);
                Kit.Fx("RoR2/Base/Common/VFX/OmniExplosionVFXQuick.prefab", a, 1.2f);
            });
        }
    }

    public class HarpoonLodge
    {
        public CharacterBody target; public Vector3 point; public bool pullsTarget; public LineRenderer line; public GameObject head;
    }

    public class HarpoonManager : MonoBehaviour
    {
        public List<HarpoonLodge> lodges = new List<HarpoonLodge>();
        CharacterBody body; float hold; float tick;

        public Transform handT2;
        public Vector3 HandPos() => handT2 ? handT2.position : body.corePosition + Vector3.up * 0.3f;
        void Awake() { body = GetComponent<CharacterBody>(); }

        // ---- flying harpoon heads (local visual + hit detection, authority only)
        class Head { public GameObject go; public LineRenderer line; public Vector3 dir; public float travelled; public bool returning; }
        readonly List<Head> heads = new List<Head>();
        public const float Range = 110f, Speed = 150f;

        public static GameObject BuildHead()
        {
            var root = new GameObject("HarpoonHead");
            var mat = Plugin.Load<Material>("RoR2/Base/Toolbot/matRebar.mat");
            GameObject Part(PrimitiveType t, Vector3 pos, Vector3 scale, Vector3 rot)
            {
                var p = GameObject.CreatePrimitive(t);
                Object.Destroy(p.GetComponent<Collider>());
                p.transform.SetParent(root.transform, false);
                p.transform.localPosition = pos; p.transform.localScale = scale; p.transform.localEulerAngles = rot;
                var r = p.GetComponent<Renderer>(); if (mat) r.sharedMaterial = mat;
                return p;
            }
            Part(PrimitiveType.Cylinder, new Vector3(0, 0, -0.35f), new Vector3(0.09f, 0.5f, 0.09f), new Vector3(90, 0, 0));   // shaft
            Part(PrimitiveType.Cube, new Vector3(0, 0, 0.3f), new Vector3(0.2f, 0.2f, 0.3f), new Vector3(0, 0, 45));           // tip
            Part(PrimitiveType.Cube, new Vector3(0, 0, 0.05f), new Vector3(0.32f, 0.04f, 0.1f), Vector3.zero);                 // barb
            Part(PrimitiveType.Cube, new Vector3(0, 0, 0.05f), new Vector3(0.04f, 0.32f, 0.1f), Vector3.zero);
            return root;
        }

        public void Launch(Vector3 origin, Vector3 dir)
        {
            var h = new Head { go = BuildHead(), dir = dir.normalized };
            h.go.transform.position = origin; h.go.transform.rotation = Quaternion.LookRotation(h.dir);
            var lg = new GameObject("HarpoonChain"); lg.transform.SetParent(h.go.transform, false);
            h.line = lg.AddComponent<LineRenderer>();
            h.line.positionCount = 2; h.line.widthMultiplier = 0.12f; h.line.useWorldSpace = true;
            if (LoaderKit.Rope) h.line.sharedMaterial = LoaderKit.Rope;
            heads.Add(h);
        }

        public bool Flying => heads.Count > 0;

        void Update()
        {
            if (heads.Count == 0 || !body) return;
            for (int i = heads.Count - 1; i >= 0; i--)
            {
                var h = heads[i];
                Vector3 pos = h.go.transform.position, hand = HandPos();
                float step = Speed * Time.deltaTime;
                if (!h.returning)
                {
                    Vector3 end = pos + h.dir * step;
                    RaycastHit best = default; bool found = false; float bd = float.MaxValue;
                    foreach (var hit in Physics.SphereCastAll(pos, 0.35f, h.dir, step, LayerIndex.world.mask | LayerIndex.entityPrecise.mask, QueryTriggerInteraction.Ignore))
                    {
                        var hb = hit.collider.GetComponent<HurtBox>();
                        if (hb)
                        {
                            var tb0 = hb.healthComponent ? hb.healthComponent.body : null;
                            if (!tb0 || tb0 == body || tb0.teamComponent.teamIndex == body.teamComponent.teamIndex) continue;
                        }
                        if (hit.distance < bd) { bd = hit.distance; best = hit; found = true; }
                    }
                    if (found)
                    {
                        var hb = best.collider.GetComponent<HurtBox>();
                        var tb = hb && hb.healthComponent ? hb.healthComponent.body : null;
                        Vector3 p = best.point == Vector3.zero ? pos + h.dir * bd : best.point;
                        h.go.transform.position = p;
                        Add(tb, p, h.go);
                        if (h.line) Destroy(h.line.gameObject);
                        var imp = Plugin.Load<GameObject>("RoR2/Base/Toolbot/ImpactSpear.prefab");
                        if (imp) EffectManager.SpawnEffect(imp, new EffectData { origin = p, rotation = Util.QuaternionSafeLookRotation(-h.dir), scale = 1f }, false);
                        heads.RemoveAt(i); continue;
                    }
                    h.go.transform.position = end; h.travelled += step;
                    if (h.travelled >= Range) h.returning = true;
                }
                else
                {
                    Vector3 to = hand - pos;
                    if (to.magnitude <= step + 1f)
                    {
                        Destroy(h.go); heads.RemoveAt(i);
                        if (body.skillLocator && body.skillLocator.secondary) body.skillLocator.secondary.AddOneStock();
                        continue;
                    }
                    h.dir = to.normalized;
                    h.go.transform.position = pos + h.dir * step * 1.2f;
                    h.go.transform.rotation = Quaternion.LookRotation(-h.dir);
                }
                if (h.line) { h.line.SetPosition(0, hand); h.line.SetPosition(1, h.go.transform.position); }
            }
        }

        public void Add(CharacterBody target, Vector3 point, GameObject head = null)
        {
            if (lodges.Count >= 3) Explode(lodges[0]);
            var l = new HarpoonLodge { head = head, target = target, point = point, pullsTarget = target && !Kit.IsBoss(target) && TargetMass(target) < OwnerMass(body) };
            var go = new GameObject("HarpoonRope");
            l.line = go.AddComponent<LineRenderer>();
            l.line.positionCount = 2; l.line.widthMultiplier = 0.12f; l.line.useWorldSpace = true;
            if (LoaderKit.Rope) l.line.sharedMaterial = LoaderKit.Rope;
            lodges.Add(l);
        }

        static float TargetMass(CharacterBody t)
        {
            if (t.characterMotor) return t.characterMotor.mass;
            return t.rigidbody ? t.rigidbody.mass : 0f;
        }
        static float OwnerMass(CharacterBody b) => b && b.characterMotor ? b.characterMotor.mass : 300f;

        void Remove(HarpoonLodge l) { if (l.head) Destroy(l.head); if (l.line) Destroy(l.line.gameObject); lodges.Remove(l); }

        void Explode(HarpoonLodge l)
        {
            Vector3 p = l.target ? l.target.corePosition : l.point;
            if (body) SkillOps.Send(gameObject, "harpoonhit", p, Vector3.zero, 0f, 0f, null);
            Remove(l);
        }

        public bool Detach()
        {
            bool any = lodges.Count > 0;
            foreach (var l in new List<HarpoonLodge>(lodges)) Explode(l);
            return any;
        }

        void FixedUpdate()
        {
            if (!body || !body.hasEffectiveAuthority) return;
            tick += Time.fixedDeltaTime;
            var handT = body.modelLocator && body.modelLocator.modelTransform ? body.modelLocator.modelTransform : transform;
            Vector3 hand = HandPos();
            foreach (var l in new List<HarpoonLodge>(lodges))
            {
                if (l.target && (!l.target.healthComponent || !l.target.healthComponent.alive)) { Remove(l); continue; }
                Vector3 tp = l.target ? l.target.corePosition : l.point;
                if (l.line) { l.line.SetPosition(0, hand); l.line.SetPosition(1, tp); }
                if (l.head) { l.head.transform.position = tp; }
                Vector3 toLoader = body.corePosition - tp;
                if (l.pullsTarget)
                {
                    // like the gauntlet: reel the target in at a steady speed, and let it settle in front of her instead of overshooting
                    if (l.target)
                    {
                        float dist = toLoader.magnitude;
                        float spd = dist < 4f ? 0f : Mathf.Min(55f, 12f + dist * 1.5f);
                        SkillOps.Send(gameObject, "harpoonpull", toLoader.normalized, Vector3.zero, spd, 0f, l.target.gameObject);
                    }
                }
                else if (body.characterMotor)
                {
                    float dist = toLoader.magnitude;
                    if (dist > 4f)
                    {
                        Vector3 d = -toLoader.normalized;
                        body.characterMotor.velocity = Vector3.MoveTowards(body.characterMotor.velocity, d * Mathf.Min(32f, 8f + dist), 140f * Time.fixedDeltaTime);
                        if (d.y > 0.2f) body.characterMotor.Motor.ForceUnground();
                    }
                }
            }
            if (tick >= 0.05f) tick = 0f;
        }

        void OnDestroy() { foreach (var l in lodges) if (l.line) Destroy(l.line.gameObject); }
    }

    public class FireHarpoonState : KState
    {
        const float HoldTime = 0.25f;
        bool done;
        public override void OnEnter()
        {
            base.OnEnter();
            StartAimMode(0.5f, false);
            forced = isAuthority && Time.frameCount - LoaderKit.ForcedFrame <= 2;
        }
        bool forced;
        public override void FixedUpdate()
        {
            base.FixedUpdate();
            if (!isAuthority || done) return;
            if (forced)
            {
                // no charges left: this press only detonates the lodged harpoons
                done = true;
                var m0 = gameObject.GetComponent<HarpoonManager>();
                if (m0 != null && m0.Detach()) TryPlay(new[] { "Gesture, Override" }, new[] { "FireYankHook", "FireHook" }, 0.4f);
                outer.SetNextStateToMain(); return;
            }
            if (!inputBank.skill2.down && fixedAge < HoldTime) { done = true; Launch(); }            // quick click: fire
            else if (inputBank.skill2.down && fixedAge >= HoldTime)                                    // long press: detonate every lodged harpoon
            {
                done = true;
                var mgr = gameObject.GetComponent<HarpoonManager>();
                if (activatorSkillSlot) activatorSkillSlot.AddOneStock();                               // not a launch, no charge spent
                if (mgr != null && mgr.Detach()) TryPlay(new[] { "Gesture, Override" }, new[] { "FireYankHook", "FireHook" }, 0.4f);
            }
            if (done) outer.SetNextStateToMain();
        }
        void Launch()
        {
            TryPlay(new[] { "Gesture, Override" }, new[] { "FireHook", "FireYankHook" }, 0.4f);
            var ray = GetAimRay();
            var mgr = gameObject.GetComponent<HarpoonManager>() ?? gameObject.AddComponent<HarpoonManager>();
            var mz = Muz("MuzzleRight", "HandR", "MuzzleLeft");
            mgr.handT2 = mz;
            Vector3 from = mz ? mz.position : ray.origin;
            Vector3 target = ray.origin + ray.direction * HarpoonManager.Range;
            if (Physics.Raycast(ray, out var h, HarpoonManager.Range, LayerIndex.world.mask | LayerIndex.entityPrecise.mask)) target = h.point;
            mgr.Launch(from, (target - from).normalized);
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Skill;
    }

    // ---------------------------------------------------------------- MUL-T: OverClock
    public static class ToolbotKit
    {
        public static void Register()
        {
            Kit.Reg("RoR2/Base/Toolbot/ToolbotBody.prefab", "special", "ToolbotOverClock", "OverClock",
                "Ball up into box form and <style=cIsDamage>spin wildly for 5s</style>, sawing everything around you for <style=cIsDamage>110% damage</style> " +
                "while both weapons rapidly fire off <style=cIsDamage>inaccurate shots</style> in every direction.",
                typeof(OverClockState), 20f, "RoR2/Base/Toolbot/ToolbotBodyToolbotDash.asset", "Body");
            SkillOps.Add("overclocksaw", (o, a, b, f1, f2, t) => Kit.Blast(o, a, 7f, 1.1f, 300f));
        }
    }

    public class OverClockState : KState
    {
        const float Duration = 5f;
        float nextShot, nextSaw, oldTurn;
        public override void OnEnter()
        {
            base.OnEnter();
            TryPlay(new[] { "Body" }, new[] { "Dash", "ToBox" }, 0.2f);
            if (characterDirection) { oldTurn = characterDirection.turnSpeed; characterDirection.turnSpeed = 5000f; }
        }
        public override void FixedUpdate()
        {
            base.FixedUpdate();
            if (characterDirection) characterDirection.forward = Quaternion.Euler(0f, 1100f * Time.fixedDeltaTime, 0f) * characterDirection.forward;
            if (isAuthority)
            {
                nextSaw -= Time.fixedDeltaTime; nextShot -= Time.fixedDeltaTime;
                if (nextSaw <= 0f) { nextSaw = 0.2f; Op("overclocksaw", characterBody.corePosition, Vector3.zero); Kit.Fx("RoR2/Base/Common/VFX/OmniImpactVFXSlash.prefab", characterBody.corePosition + Random.onUnitSphere * 3f, 1.5f); }
                if (nextShot <= 0f)
                {
                    nextShot = 0.06f;
                    var d = Random.onUnitSphere; d.y *= 0.3f;
                    new BulletAttack
                    {
                        owner = gameObject, weapon = gameObject, origin = characterBody.corePosition, aimVector = d.normalized,
                        damage = damageStat * 0.7f, force = 100f, procCoefficient = 0.6f, maxDistance = 45f, radius = 0.2f,
                        isCrit = RollCrit(), falloffModel = BulletAttack.FalloffModel.None,
                        tracerEffectPrefab = Plugin.Load<GameObject>("RoR2/Base/Commando/TracerCommandoDefault.prefab"),
                        hitEffectPrefab = Plugin.Load<GameObject>("RoR2/Base/Commando/HitsparkCommando.prefab")
                    }.Fire();
                }
                if (fixedAge >= Duration) outer.SetNextStateToMain();
            }
        }
        public override void OnExit()
        {
            if (characterDirection && oldTurn > 0f) characterDirection.turnSpeed = oldTurn;
            base.OnExit();
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Pain;
    }
}

namespace SkillPack
{
    public class PhantomGlide : MonoBehaviour
    {
        Vector3 a, b; float dur, t;
        public void Go(Vector3 from, Vector3 to, float d) { a = from; b = to; dur = Mathf.Max(0.05f, d); }
        void Update()
        {
            t += Time.deltaTime;
            transform.position = Vector3.Lerp(a, b, Mathf.Clamp01(t / dur));
            if (t >= dur + 0.15f) Destroy(gameObject);
        }
    }
}
