using EntityStates;
using R2API;
using RoR2;
using RoR2.Projectile;
using RoR2.Skills;
using UnityEngine;
using UnityEngine.Networking;
using R2API.Networking.Interfaces;

namespace SkillPack
{
    // Artificer: Xi Bolt (primary alt) and Xi Beam (special alt). Both are built from base-game assets:
    // her lightning bolt projectile, tracer, muzzle effects, animations and existing skill icons.
    // Numbers are placeholders (no specifics were given yet).
    public static class XiSkills
    {
        public static SkillDef Bolt, Beam, Barrier;
        public static GameObject BarrierPrefab;
        public const float BarrierDuration = 5f, BarrierCooldown = 10f, BarrierRadius = 3f * 7f;   // 3x the Engineer bubble's ~7m radius
        public static bool BarrierRegistered;
        public static int BoltShots;
        public static GameObject BoltProjectile;

        public const float BarrierPerHit = 0.05f;                    // each bolt hit grants barrier worth 5% of max health
        public const float BeamBarrierPerSecond = 0.10f;             // extending the beam spends barrier worth 10% of max health per second

        public const float BoltDamage = 2.2f, BoltInterval = 0.35f, BoltSpeed = 120f;
        public const float BeamTickDamage = 0.375f, BeamTick = 0.1f, BeamBaseTime = 4f, BeamRange = 45f, BeamCooldown = 10f;

        public static void Register()
        {
            var mage = Plugin.LoadBody("Prefabs/CharacterBodies/MageBody");
            if (!mage) { Plugin.Log.LogError("MageBody not found, Xi skills not added."); return; }
            var loc = mage.GetComponent<SkillLocator>();

            Bolt = Plugin.MakeSkill("MageXiBolt", typeof(XiBoltState), "Weapon", 0f, "Xi Bolt",
                "Fire a fast lightning bolt for <style=cIsDamage>220% damage</style>. Hitting a target grants <style=cIsUtility>barrier equal to 5% of max health</style>.");
            Bolt.mustKeyPress = false;
            Bolt.isCombatSkill = true;
            Bolt.icon = Plugin.IconOf("RoR2/Base/Mage/MageBodyFireLightningBolt.asset");   // her Lightning Bolt icon (recolored to Xi later)
            Plugin.AddVariant(mage, loc.primary, Bolt);

            Beam = Plugin.MakeSkill("MageXiBeam", typeof(XiBeamState), "Weapon", BeamCooldown, "Xi Beam",
                "Hold to channel a beam for 4s, hitting for <style=cIsDamage>37.5% damage</style> every 0.1s. Keep holding to continue, spending <style=cIsUtility>10% max health of barrier per second</style>.");
            Beam.isCombatSkill = true;
            Beam.beginSkillCooldownOnSkillEnd = true;   // the cooldown starts when the channel ends
            Beam.icon = Plugin.IconOf("RoR2/Base/Mage/MageBodyFlyUp.asset");   // her Ion Surge icon (recolored to Xi later)
            Plugin.AddVariant(mage, loc.special, Beam);

            Barrier = Plugin.MakeSkill("MageXiBarrier", typeof(XiBarrierState), "Weapon", BarrierCooldown, "Xi Barrier",
                "Surround yourself with a huge barrier (3x the Engineer's bubble) that <style=cIsUtility>completely blocks enemy projectiles</style> for 5s and moves with you.");
            Barrier.icon = Plugin.IconOf("RoR2/Base/Engi/EngiBodyPlaceBubbleShield.asset");   // reuse the Engineer's bubble shield icon
            Plugin.AddVariant(mage, loc.utility, Barrier);

            BuildBarrier();
            BuildBolt();
            BuildArmorBuff();
            XiColor.Apply();   // recolor icons and the shield to the Xi Construct's colors once the game has loaded
            R2API.Networking.NetworkingAPI.RegisterMessageType<XiDrainMessage>();
            BarrierRegistered = true;
        }

        static void BuildArmorBuff()
        {
            // A Xi Bolt hit on a target grants the shooter barrier.
            GlobalEventManager.onServerDamageDealt += report =>
            {
                var inflictor = report.damageInfo != null ? report.damageInfo.inflictor : null;
                if (!inflictor || !inflictor.GetComponent<XiBoltMarker>()) return;
                var hc = report.attackerBody ? report.attackerBody.healthComponent : null;
                if (hc) hc.AddBarrier(hc.fullCombinedHealth * BarrierPerHit);
            };
        }

        // Clone of the Engineer's bubble shield. Its own timing states are replaced so it lasts 3s and
        // follows the Artificer (attached to her body) instead of staying where it was dropped.
        static void BuildBarrier()
        {
            // Start from the Engineer's bubble only for its networked, body-anchored shell; its look is removed.
            var src = Plugin.Load<GameObject>("RoR2/Base/Engi/EngiBubbleShield.prefab");
            if (!src) { Plugin.Log.LogError("Engineer bubble shield prefab not found, Xi Barrier has no barrier."); return; }

            BarrierPrefab = PrefabAPI.InstantiateClone(src, "XiBarrier", true);
            foreach (var r in BarrierPrefab.GetComponentsInChildren<Renderer>(true)) Object.Destroy(r);
            foreach (var ps in BarrierPrefab.GetComponentsInChildren<ParticleSystem>(true)) Object.Destroy(ps);
            foreach (var l in BarrierPrefab.GetComponentsInChildren<Light>(true)) Object.Destroy(l);
            if (!BarrierPrefab.GetComponent<NetworkedBodyAttachment>()) BarrierPrefab.AddComponent<NetworkedBodyAttachment>();
            var timer = BarrierPrefab.GetComponent<DestroyOnTimer>() ?? BarrierPrefab.AddComponent<DestroyOnTimer>();
            timer.duration = BarrierDuration;

            // Look: a sphere wearing the barrier buff's own material, in Xi yellow.
            var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.Destroy(sphere.GetComponent<Collider>());
            sphere.name = "XiBarrierVisual";
            sphere.transform.SetParent(BarrierPrefab.transform, false);
            sphere.transform.localScale = Vector3.one * (BarrierRadius * 2f);
            var mat = Plugin.Load<Material>("RoR2/Base/BarrierOnKill/matBarrier.mat");
            var mr = sphere.GetComponent<MeshRenderer>();
            if (mat) { var m = new Material(mat); foreach (var p in new[] { "_TintColor", "_Color" }) if (m.HasProperty(p)) m.SetColor(p, XiColor.Shift(m.GetColor(p))); mr.sharedMaterial = m; }
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            BarrierPrefab.AddComponent<XiProjectileBlocker>().radius = BarrierRadius;
        }

        // Reuse an existing skill's icon: the first variant whose name contains any hint; if none matches, the variant at fallbackIndex.
        static Sprite FindIcon(GenericSkill slot, int fallbackIndex, params string[] hints)
        {
            var variants = slot.skillFamily.variants;
            foreach (var v in variants)
            {
                if (!v.skillDef) continue;
                string n = v.skillDef.skillName.ToLower();
                foreach (var h in hints) if (n.Contains(h)) return v.skillDef.icon;
            }
            int i = Mathf.Clamp(fallbackIndex, 0, variants.Length - 1);
            return variants.Length > 0 && variants[i].skillDef ? variants[i].skillDef.icon : null;
        }

        static void BuildBolt()
        {
            var src = Plugin.Load<GameObject>("RoR2/DLC1/MajorAndMinorConstruct/MinorConstructProjectile.prefab");
            if (!src) { Plugin.Log.LogError("Artificer lightning bolt projectile not found, Xi Bolt has no projectile."); return; }

            BoltProjectile = PrefabAPI.InstantiateClone(src, "XiBolt", true);
            var pc = BoltProjectile.GetComponent<ProjectileController>();
            if (pc && !pc.ghostPrefab) pc.ghostPrefab = Plugin.Load<GameObject>("RoR2/DLC1/MajorAndMinorConstruct/MinorConstructProjectileGhost.prefab");
            var simple = BoltProjectile.GetComponent<ProjectileSimple>();
            if (simple) simple.desiredForwardSpeed = BoltSpeed;   // faster than the stock bolt
            BoltProjectile.AddComponent<XiBoltMarker>();   // lets the hit event recognise Xi Bolt hits
            ContentAddition.AddProjectile(BoltProjectile);
        }
    }

    public class XiBoltMarker : MonoBehaviour { }

    // Plays a base-game animation only if the Artificer's animator really has that state, trying each layer in turn.
    public abstract class XiStateBase : BaseState
    {
        protected bool Play(string state, string rateParam, float duration, params string[] layers)
        {
            var a = GetModelAnimator();
            if (!a) return false;
            foreach (var layer in layers)
            {
                int li = a.GetLayerIndex(layer);
                if (li < 0 || !a.HasState(li, Animator.StringToHash(state))) continue;
                bool hasRate = false;
                foreach (var p in a.parameters) if (p.name == rateParam) hasRate = true;
                if (hasRate) PlayAnimation(layer, state, rateParam, duration); else PlayAnimation(layer, state);
                return true;
            }
            return false;
        }
    }

    // Same cast animation as the Artificer's own bolt; muzzle flash and projectile are the Alpha Construct's.
    public class XiBoltState : XiStateBase
    {
        float duration;

        public override void OnEnter()
        {
            base.OnEnter();
            duration = XiSkills.BoltInterval / attackSpeedStat;
            StartAimMode(2f, false);
            string hand = (XiSkills.BoltShots++ % 2 == 0) ? "Left" : "Right";
            if (!Play("FireGauntlet" + hand, "FireGauntlet.playbackRate", duration, "Gesture, Additive", "Gesture, Override"))
                Play("Cast1" + hand, "FireGauntlet.playbackRate", duration, "Gesture, Additive", "Gesture, Override");
            var flash = Plugin.Load<GameObject>("RoR2/DLC1/MajorAndMinorConstruct/MuzzleflashMinorConstruct.prefab");
            if (flash) EffectManager.SimpleMuzzleFlash(flash, gameObject, "Muzzle" + hand, false);
            if (isAuthority && XiSkills.BoltProjectile)
            {
                Ray aim = GetAimRay();
                ProjectileManager.instance.FireProjectile(XiSkills.BoltProjectile, aim.origin,
                    Util.QuaternionSafeLookRotation(aim.direction), gameObject,
                    damageStat * XiSkills.BoltDamage, 0f, RollCrit());
            }
        }

        public override void FixedUpdate()
        {
            base.FixedUpdate();
            if (fixedAge >= duration && isAuthority) outer.SetNextStateToMain();
        }

        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Skill;
    }

    // Channeled beam: hold the button, a hitscan beam ticks every 0.1s. Visuals are the Xi Construct's own: its
    // laser (shrunk) as the charge glow at the hand, and its beam material drawn as a real line out to the target.
    public class XiBeamState : XiStateBase
    {
        float tickTimer, drainTimer;
        GameObject chargeGlow, beamObject;
        LineRenderer line;
        Vector3 beamEnd;
        bool loopStarted, beamOn;
        Material lineMat;
        const float EntryTime = 0.4f, BeamWidth = 0.32f;

        public override void OnEnter()
        {
            base.OnEnter();
            Play("PrepFlamethrower", "Flamethrower.playbackRate", EntryTime, "Gesture, Additive", "Gesture, Override");
            try
            {
                var glow = Plugin.Load<GameObject>("RoR2/DLC1/MajorAndMinorConstruct/LaserMajorConstruct.prefab");
                var muzzle = FindModelChild("MuzzleRight");
                if (glow && muzzle)
                {
                    chargeGlow = Object.Instantiate(glow, muzzle.position, muzzle.rotation, muzzle);
                    chargeGlow.transform.localScale = Vector3.one * 0.05f;   // much smaller charge effect
                }
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Xi Beam charge glow failed: " + e.Message); }

            beamObject = new GameObject("XiBeamLine");
            line = beamObject.AddComponent<LineRenderer>();
            line.positionCount = 2;
            line.useWorldSpace = true;
            line.widthMultiplier = BeamWidth;
            line.numCapVertices = 4;
            line.textureMode = LineTextureMode.Stretch;
            var mat = Plugin.Load<Material>("RoR2/DLC1/MajorAndMinorConstruct/matMajorConstructBeam.mat");
            if (mat) { lineMat = new Material(mat); line.sharedMaterial = lineMat; }
            line.startColor = line.endColor = new Color(1f, 0.85f, 0.15f, 1f);
            line.enabled = false;
        }

        public override void FixedUpdate()
        {
            base.FixedUpdate();
            StartAimMode(0.5f, false);

            // Hold first: the charge pose plays, nothing is drawn and nothing is hit until the entry time is over.
            if (fixedAge < EntryTime)
            {
                if (isAuthority && !inputBank.skill4.down) outer.SetNextStateToMain();
                return;
            }
            if (!loopStarted)
            {
                loopStarted = true;
                beamOn = true;
                if (chargeGlow) Object.Destroy(chargeGlow);
                Play("Flamethrower", "Flamethrower.playbackRate", XiSkills.BeamBaseTime, "Gesture, Additive", "Gesture, Override");
            }

            Ray aim = GetAimRay();
            var muzzleT = FindModelChild("MuzzleRight");
            Vector3 start = muzzleT ? muzzleT.position : aim.origin;
            Vector3 end = aim.origin + aim.direction * XiSkills.BeamRange;
            int mask = LayerIndex.world.mask | LayerIndex.entityPrecise.mask;
            if (Physics.Raycast(aim.origin, aim.direction, out var hit, XiSkills.BeamRange, mask, QueryTriggerInteraction.Ignore)) end = hit.point;
            if (line) { line.enabled = true; line.SetPosition(0, start); line.SetPosition(1, end); }
            beamEnd = end;

            tickTimer -= Time.fixedDeltaTime;
            if (tickTimer <= 0f && isAuthority)
            {
                tickTimer += XiSkills.BeamTick / attackSpeedStat;
                new BulletAttack
                {
                    owner = gameObject, weapon = gameObject,
                    origin = aim.origin, aimVector = aim.direction,
                    minSpread = 0f, maxSpread = 0f,
                    damage = damageStat * XiSkills.BeamTickDamage,
                    force = 0f, procCoefficient = 0.3f,
                    isCrit = RollCrit(),
                    maxDistance = XiSkills.BeamRange,
                    radius = 0.4f, smartCollision = true,
                    muzzleName = "MuzzleRight",
                    damageType = DamageType.Generic
                }.Fire();
                // Impact blasts are occasional, small and scattered around the hit point rather than one per tick.
                if (Random.value < 0.2f)
                {
                    var fx = Plugin.Load<GameObject>("RoR2/DLC1/MajorAndMinorConstruct/OmniExplosionVFXMajorConstruct.prefab");
                    if (fx)
                        EffectManager.SpawnEffect(fx, new EffectData
                        {
                            origin = end + Random.insideUnitSphere * 0.8f,
                            scale = Random.Range(0.25f, 0.6f)
                        }, true);
                }
            }

            if (!isAuthority) return;
            if (!inputBank.skill4.down) { outer.SetNextStateToMain(); return; }

            // After the base 4s, holding on spends 10% max health of barrier per second.
            if (fixedAge >= XiSkills.BeamBaseTime)
            {
                drainTimer -= Time.fixedDeltaTime;
                if (drainTimer <= 0f)
                {
                    drainTimer += 0.5f;
                    var hc = characterBody.healthComponent;
                    float cost = hc.fullCombinedHealth * XiSkills.BeamBarrierPerSecond * 0.5f;
                    if (hc.barrier < cost) { outer.SetNextStateToMain(); return; }   // no barrier left to pay for it
                    if (NetworkServer.active) hc.SetBarrier(hc.barrier - cost);
                    else new XiDrainMessage(gameObject).Send(R2API.Networking.NetworkDestination.Server);
                }
            }
        }

        // Animate the beam every frame: a flowing texture and a throbbing width.
        public override void Update()
        {
            base.Update();
            if (!beamOn || !line) return;
            float t = Time.time;
            line.widthMultiplier = BeamWidth * (1f + 0.35f * Mathf.Sin(t * 40f));
            if (lineMat) lineMat.mainTextureOffset = new Vector2(-t * 3f, 0f);
        }

        public override void OnExit()
        {
            if (!Play("ExitFlamethrower", "ExitFlamethrower.playbackRate", 0.2f, "Gesture, Additive", "Gesture, Override"))
                PlayCrossfade("Gesture, Override", "BufferEmpty", 0.2f);
            if (chargeGlow) Object.Destroy(chargeGlow);
            if (beamObject) Object.Destroy(beamObject);
            base.OnExit();
        }

        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.PrioritySkill;
    }

    // Client to server: spend barrier for the beam extension.
    public class XiDrainMessage : INetMessage
    {
        NetworkInstanceId netId;
        public XiDrainMessage() { }
        public XiDrainMessage(GameObject body) { netId = body.GetComponent<NetworkIdentity>().netId; }
        public void Serialize(NetworkWriter w) { w.Write(netId); }
        public void Deserialize(NetworkReader r) { netId = r.ReadNetworkId(); }
        public void OnReceived()
        {
            if (!NetworkServer.active) return;
            var obj = Util.FindNetworkObject(netId);
            var body = obj ? obj.GetComponent<CharacterBody>() : null;
            if (body && body.healthComponent) { var hc = body.healthComponent; hc.SetBarrier(Mathf.Max(0f, hc.barrier - hc.fullCombinedHealth * XiSkills.BeamBarrierPerSecond * 0.5f)); }
        }
    }

    // Destroys every enemy projectile that enters the barrier (server-side), and nothing else.
    public class XiProjectileBlocker : MonoBehaviour
    {
        public float radius = 20f;
        void FixedUpdate()
        {
            if (!NetworkServer.active) return;
            var team = GetComponent<TeamFilter>();
            foreach (var c in Physics.OverlapSphere(transform.position, radius, LayerIndex.projectile.mask, QueryTriggerInteraction.Collide))
            {
                var pc = c.GetComponentInParent<RoR2.Projectile.ProjectileController>();
                if (!pc) continue;
                var ptf = pc.GetComponent<TeamFilter>();
                if (team && ptf && ptf.teamIndex == team.teamIndex) continue;   // allied projectiles pass
                Object.Destroy(pc.gameObject);
            }
        }
    }

    // Server spawns the shield attached to the Artificer's body, on the Artificer's team.
    public class XiBarrierState : XiStateBase
    {
        public override void OnEnter()
        {
            base.OnEnter();
            // Hands-up pose if her animator has it, otherwise the same cast pose as her bolt.
            if (!Play("HoldGauntletsUp", "FireGauntlet.playbackRate", 0.6f, "Gesture, Additive", "Gesture, Override"))
                Play("FireGauntletLeft", "FireGauntlet.playbackRate", 0.6f, "Gesture, Additive", "Gesture, Override");
            if (NetworkServer.active && XiSkills.BarrierPrefab)
            {
                var go = Object.Instantiate(XiSkills.BarrierPrefab, characterBody.corePosition, Quaternion.identity);
                var tf = go.GetComponent<TeamFilter>();
                if (tf) tf.teamIndex = characterBody.teamComponent.teamIndex;
                go.GetComponent<NetworkedBodyAttachment>().AttachToGameObjectAndSpawn(characterBody.gameObject);
            }
            outer.SetNextStateToMain();
        }

        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Any;
    }
}
