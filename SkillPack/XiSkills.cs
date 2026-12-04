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
        public static BuffDef BarrierBuff;
        public const float BarrierDuration = 5f, BarrierCooldown = 10f;
        static float barrierRadius;
        // 1.5x the Engineer bubble's real radius (read from its own ward), used for both the visual and the projectile-blocking hitbox
        public static float BarrierRadius
        {
            get
            {
                if (barrierRadius > 0f) return barrierRadius;
                float r = 0f;
                try
                {
                    var src = Plugin.Load<GameObject>("RoR2/Base/Engi/EngiBubbleShield.prefab");
                    var w = src ? src.GetComponentInChildren<BuffWard>(true) : null;
                    if (w) r = w.radius;
                }
                catch { }
                if (r < 2f) r = 7f;
                barrierRadius = r * 1.5f;
                Plugin.Log.LogInfo("Xi barrier radius " + barrierRadius + " (bubble ward " + r + ")");
                return barrierRadius;
            }
        }
        public static bool BarrierRegistered;
        public static int BoltShots;
        public static GameObject BoltProjectile;

        public const float BarrierPerHit = 0.05f;                    // each bolt hit grants barrier worth 5% of max health
        public const float BeamBarrierPerSecond = 0.10f;             // extending the beam spends barrier worth 10% of max health per second

        public const float BoltDamage = 2.2f, BoltInterval = 0.35f, BoltSpeed = 120f;
        public const float BeamTick = 0.05f, ChainRange = 20f, ChainMax = 5, BeamBaseTime = 4f, BeamRange = 45f, BeamCooldown = 10f;

        // Half the Artificer's Flamethrower damage per second, read from the game's own configuration.
        public static float BeamDps
        {
            get
            {
                if (dps < 0f)
                {
                    const string k = "RoR2/Base/Mage/EntityStates.Mage.Weapon.Flamethrower.asset";
                    float total = 12f, dur = 2f;
                    float.TryParse(Plugin.EscString(k, "totalDamageCoefficient"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out total);
                    float.TryParse(Plugin.EscString(k, "baseFlamethrowerDuration"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out dur);
                    if (total <= 0f) total = 12f;
                    if (dur <= 0f) dur = 2f;
                    dps = 0.5f * total / dur;
                    Plugin.Log.LogInfo("Xi Beam damage per second = " + dps + "x (half of the Flamethrower's " + total + " over " + dur + "s)");
                }
                return dps;
            }
        }
        static float dps = -1f;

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
                "Hold to channel a beam for 4s, dealing <style=cIsDamage>half the Flamethrower's damage per second</style>, and <style=cIsUtility>arcing to up to 4 more enemies</style> near the one it hits. Keep holding to continue, spending <style=cIsUtility>10% max health of barrier per second</style>.");
            Beam.isCombatSkill = true;
            Beam.beginSkillCooldownOnSkillEnd = true;   // the cooldown starts when the channel ends
            Beam.icon = Plugin.IconOf("RoR2/Base/Mage/MageBodyFlyUp.asset");   // her Ion Surge icon (recolored to Xi later)
            Plugin.AddVariant(mage, loc.special, Beam);

            Barrier = Plugin.MakeSkill("MageXiBarrier", typeof(XiBarrierState), "Weapon", BarrierCooldown, "Xi Barrier",
                "Surround yourself with a huge barrier (1.5x the Engineer's bubble) that <style=cIsUtility>completely blocks enemy projectiles</style> for 5s and moves with you.");
            Barrier.icon = Plugin.IconOf("RoR2/Base/Engi/EngiBodyPlaceBubbleShield.asset");   // reuse the Engineer's bubble shield icon
            Plugin.AddVariant(mage, loc.utility, Barrier);

            BuildBarrier();
            BuildBolt();
            BuildArmorBuff();
            XiColor.Apply();   // recolor icons and the shield to the Xi Construct's colors once the game has loaded
            R2API.Networking.NetworkingAPI.RegisterMessageType<XiDrainMessage>();
            R2API.Networking.NetworkingAPI.RegisterMessageType<XiChainMessage>();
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
        // The barrier is a buff on the Artificer: its sphere and projectile blocking live on her body (see BuffVisuals).
        static void BuildBarrier()
        {
            BarrierBuff = ScriptableObject.CreateInstance<BuffDef>();
            BarrierBuff.name = "SkillPackXiBarrier";
            BarrierBuff.buffColor = new Color(1f, 0.5f, 0.05f);
            BarrierBuff.canStack = false;
            try
            {
                var tex = Plugin.Load<Texture2D>("RoR2/Base/Common/texBuffGenericShield.tif");
                if (tex) BarrierBuff.iconSprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
            }
            catch { }
            ContentAddition.AddBuffDef(BarrierBuff);
            BuffVisuals.Init();
            R2API.Networking.NetworkingAPI.RegisterMessageType<XiBarrierMessage>();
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
        const float EntryTime = 0.95f, BeamWidth = 0.32f;   // a real charge-up before the beam starts
        bool chargeFx2;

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
                    chargeGlow.transform.localScale = Vector3.one * 0.03f;   // sized to match the beam, and kept for the whole channel
                    // Particle systems ignore parent scale unless told to follow it, which made the startup far too big.
                    foreach (var ps in chargeGlow.GetComponentsInChildren<ParticleSystem>(true))
                    {
                        var m0 = ps.main; m0.scalingMode = ParticleSystemScalingMode.Hierarchy;
                        m0.startSizeMultiplier *= 0.5f; m0.startSpeedMultiplier *= 0.5f;
                    }
                    foreach (var l in chargeGlow.GetComponentsInChildren<Light>(true)) Object.Destroy(l);   // no lighting from the beam
                    foreach (var tr in chargeGlow.GetComponentsInChildren<TrailRenderer>(true)) tr.widthMultiplier *= 0.1f;
                    foreach (var lr in chargeGlow.GetComponentsInChildren<LineRenderer>(true)) lr.widthMultiplier *= 0.1f;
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
                // charge-up: hand magic gathers and grows until the beam fires
                if (!chargeFx2 || (fixedAge > EntryTime * 0.5f && chargeFx2 && Mathf.Abs(fixedAge - EntryTime * 0.5f) < Time.fixedDeltaTime))
                { chargeFx2 = true; XiCastFx.Hands(FindModelChild("MuzzleLeft"), FindModelChild("MuzzleRight"), Mathf.Lerp(0.8f, 1.6f, fixedAge / EntryTime)); }
                if (chargeGlow) chargeGlow.transform.localScale = Vector3.one * Mathf.Lerp(0.01f, 0.03f, fixedAge / EntryTime);
                if (isAuthority && !inputBank.skill4.down) outer.SetNextStateToMain();
                return;
            }
            if (!loopStarted)
            {
                loopStarted = true;
                beamOn = true;
                Play("Flamethrower", "Flamethrower.playbackRate", XiSkills.BeamBaseTime, "Gesture, Additive", "Gesture, Override");
            }

            Ray aim = GetAimRay();
            var muzzleT = FindModelChild("MuzzleRight");
            Vector3 start = muzzleT ? muzzleT.position : aim.origin;
            var targets = new System.Collections.Generic.List<HealthComponent>();
            var points = new System.Collections.Generic.List<Vector3>();
            XiChain.Compute(aim.origin, aim.direction, characterBody.teamComponent.teamIndex, characterBody, targets, points);
            Vector3 end = points.Count > 0 ? points[0] : aim.origin + aim.direction * XiSkills.BeamRange;
            if (line) { line.enabled = true; line.SetPosition(0, start); line.SetPosition(1, end); }
            beamEnd = end;
            DrawChain(points);

            tickTimer -= Time.fixedDeltaTime;
            if (tickTimer <= 0f && isAuthority)
            {
                tickTimer += XiSkills.BeamTick / attackSpeedStat;
                bool crit = RollCrit();
                float dmg = damageStat * XiSkills.BeamDps * XiSkills.BeamTick;
                if (NetworkServer.active) XiChain.Apply(gameObject, aim.origin, aim.direction, dmg, crit);
                else new XiChainMessage(gameObject, aim.origin, aim.direction, dmg, crit).Send(R2API.Networking.NetworkDestination.Server);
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

        readonly System.Collections.Generic.List<LineRenderer> chainLines = new System.Collections.Generic.List<LineRenderer>();

        // Arcs from each hit enemy to the next (points[0] is the first hit, the rest are the chained enemies).
        void DrawChain(System.Collections.Generic.List<Vector3> points)
        {
            int links = Mathf.Max(0, points.Count - 1);
            while (chainLines.Count < links)
            {
                var go = new GameObject("XiBeamChain");
                var lr = go.AddComponent<LineRenderer>();
                lr.positionCount = 2; lr.useWorldSpace = true; lr.widthMultiplier = BeamWidth * 0.6f; lr.numCapVertices = 4;
                lr.textureMode = LineTextureMode.Stretch;
                if (lineMat) lr.sharedMaterial = lineMat;
                lr.startColor = lr.endColor = new Color(1f, 0.85f, 0.15f, 1f);
                chainLines.Add(lr);
            }
            for (int i = 0; i < chainLines.Count; i++)
            {
                bool on = i < links;
                chainLines[i].enabled = on;
                if (on) { chainLines[i].SetPosition(0, points[i]); chainLines[i].SetPosition(1, points[i + 1]); }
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
            foreach (var lr in chainLines) if (lr) Object.Destroy(lr.gameObject);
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

    public class XiBarrierMessage : INetMessage
    {
        NetworkInstanceId netId;
        public XiBarrierMessage() { }
        public XiBarrierMessage(GameObject body) { netId = body.GetComponent<NetworkIdentity>().netId; }
        public void Serialize(NetworkWriter w) { w.Write(netId); }
        public void Deserialize(NetworkReader r) { netId = r.ReadNetworkId(); }
        public void OnReceived()
        {
            if (!NetworkServer.active) return;
            var obj = Util.FindNetworkObject(netId);
            var body = obj ? obj.GetComponent<CharacterBody>() : null;
            if (body) body.AddTimedBuff(XiSkills.BarrierBuff, XiSkills.BarrierDuration);
        }
    }

    // Server spawns the shield attached to the Artificer's body, on the Artificer's team.
    public class XiBarrierState : XiStateBase
    {
        public override void OnEnter()
        {
            base.OnEnter();
            // Hands-up pose if her animator has it, otherwise the same cast pose as her bolt.
            // The Ice Wall's cast, with its two spreading magics in dark yellow.
            if (!Play("FireWall", "FireWall.playbackRate", 0.5f, "Gesture, Additive", "Gesture, Override"))
                Play("PrepWall", "PrepWall.playbackRate", 0.5f, "Gesture, Additive", "Gesture, Override");
            XiCastFx.Hands(FindModelChild("MuzzleLeft"), FindModelChild("MuzzleRight"), 1.8f);
            if (NetworkServer.active) characterBody.AddTimedBuff(XiSkills.BarrierBuff, XiSkills.BarrierDuration);
            else if (isAuthority) new XiBarrierMessage(gameObject).Send(R2API.Networking.NetworkDestination.Server);
            outer.SetNextStateToMain();
        }

        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Any;
    }
}

namespace SkillPack
{
    // The Xi Beam's targeting: the first enemy in line is hit, then the beam jumps from enemy to enemy (up to 5 in all).
    public static class XiChain
    {
        public static void Compute(Vector3 origin, Vector3 dir, TeamIndex team, CharacterBody owner,
                                   System.Collections.Generic.List<HealthComponent> targets, System.Collections.Generic.List<Vector3> points)
        {
            Vector3 end = origin + dir * XiSkills.BeamRange;
            HealthComponent first = null;
            if (Physics.SphereCast(origin, 0.4f, dir, out var hit, XiSkills.BeamRange, LayerIndex.world.mask | LayerIndex.entityPrecise.mask, QueryTriggerInteraction.Ignore))
            {
                end = hit.point;
                var hb = hit.collider.GetComponent<HurtBox>();
                var hc = hb ? hb.healthComponent : null;
                if (hc && hc.alive && hc.body != owner && hc.body.teamComponent.teamIndex != team) first = hc;
            }
            points.Add(end);
            if (!first) return;
            targets.Add(first);
            var last = first;
            for (int n = 1; n < XiSkills.ChainMax; n++)
            {
                HealthComponent best = null; float bestD = XiSkills.ChainRange * XiSkills.ChainRange;
                foreach (var c in Physics.OverlapSphere(last.body.corePosition, XiSkills.ChainRange, LayerIndex.entityPrecise.mask, QueryTriggerInteraction.Collide))
                {
                    var hb = c.GetComponent<HurtBox>();
                    var hc = hb ? hb.healthComponent : null;
                    if (!hc || !hc.alive || targets.Contains(hc) || hc.body == owner || hc.body.teamComponent.teamIndex == team) continue;
                    float d = (hc.body.corePosition - last.body.corePosition).sqrMagnitude;
                    if (d < bestD) { bestD = d; best = hc; }
                }
                if (!best) break;
                targets.Add(best);
                points.Add(best.body.corePosition);
                last = best;
            }
        }

        public static void Apply(GameObject ownerObj, Vector3 origin, Vector3 dir, float damage, bool crit)
        {
            if (!NetworkServer.active || !ownerObj) return;
            var body = ownerObj.GetComponent<CharacterBody>();
            if (!body) return;
            var targets = new System.Collections.Generic.List<HealthComponent>();
            var points = new System.Collections.Generic.List<Vector3>();
            Compute(origin, dir, body.teamComponent.teamIndex, body, targets, points);
            foreach (var hc in targets)
                hc.TakeDamage(new DamageInfo
                {
                    attacker = ownerObj, inflictor = ownerObj,
                    damage = damage, crit = crit,
                    position = hc.body.corePosition,
                    procCoefficient = 0.3f,
                    damageType = DamageType.Generic,
                    damageColorIndex = DamageColorIndex.Default
                });
        }
    }

    public class XiChainMessage : R2API.Networking.Interfaces.INetMessage
    {
        NetworkInstanceId netId; Vector3 origin, dir; float damage; bool crit;
        public XiChainMessage() { }
        public XiChainMessage(GameObject owner, Vector3 origin, Vector3 dir, float damage, bool crit)
        { netId = owner.GetComponent<NetworkIdentity>().netId; this.origin = origin; this.dir = dir; this.damage = damage; this.crit = crit; }
        public void Serialize(NetworkWriter w) { w.Write(netId); w.Write(origin); w.Write(dir); w.Write(damage); w.Write(crit); }
        public void Deserialize(NetworkReader r) { netId = r.ReadNetworkId(); origin = r.ReadVector3(); dir = r.ReadVector3(); damage = r.ReadSingle(); crit = r.ReadBoolean(); }
        public void OnReceived() { if (!NetworkServer.active) return; var o = Util.FindNetworkObject(netId); if (o) XiChain.Apply(o, origin, dir, damage, crit); }
    }
}
