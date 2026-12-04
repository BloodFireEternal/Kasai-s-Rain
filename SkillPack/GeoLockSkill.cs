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
    // Artificer secondary alt. Hold to preview a zone and charge; release to Geo-Lock enemies inside it: they
    // cannot move, turn or use movement abilities until the debuff ends. Small enemies need no charge, large
    // ones need half a charge, bosses need a full charge and are only held for 2s. Numbers are as specified.
    public static class GeoLockSkill
    {
        public static SkillDef Def;
        public static BuffDef Buff;

        public const float Radius = 4f, ZoneBonus = 1.0f;   // fully charged: 200% size          // charged zone is 50% bigger
        public const float ChargeTime = 5f, Range = 40f, Cooldown = 25f;
        public const float LockMin = 1f, LockMax = 5f, BossLock = 3f;
        public const float LargeNeeds = 0.5f, BossNeeds = 1f;       // charge fraction required
        public const float DamageMin = 5.0f, DamageMax = 10.0f;      // 500% uncharged to 1000% fully charged

        public static GameObject LaunchFx;

        // Deep, dark Xi yellow.
        static Color DarkYellow(Color c)
        {
            Color.RGBToHSV(c, out _, out _, out float v);
            // laser yellow: fully saturated, bright, and boosted so it glows instead of reading as dirt
            var o = Color.HSVToRGB(0.14f, 1f, Mathf.Clamp01(v * 1.3f + 0.35f));
            o.a = c.a;
            return o;
        }

        public static void Register()
        {
            Kit.Try("Geo-Lock launch fx", () =>
            {
                var src = Plugin.Load<GameObject>("RoR2/Base/RoboBallBoss/RoboBallBossDelayKnockupEffect.prefab");
                if (!src) return;
                LaunchFx = PrefabAPI.InstantiateClone(src, "GeoLockLaunchFx", false);
                XiColor.RecolorObject(LaunchFx, DarkYellow);
                foreach (var l in LaunchFx.GetComponentsInChildren<Light>(true)) l.color = DarkYellow(l.color);
                if (LaunchFx.GetComponent<EffectComponent>()) ContentAddition.AddEffect(LaunchFx);
                else { Plugin.Log.LogWarning("Geo-Lock launch fx has no EffectComponent, using stock."); LaunchFx = null; }
            });
            var mage = Plugin.LoadBody("Prefabs/CharacterBodies/MageBody");
            if (!mage) { Plugin.Log.LogError("MageBody not found, Geo-Lock not added."); return; }

            Buff = ScriptableObject.CreateInstance<BuffDef>();
            Buff.name = "SkillPackGeoLock";
            Buff.buffColor = new Color(0.55f, 0.6f, 0.7f);
            Buff.canStack = false;
            Buff.isDebuff = true;
            try
            {
                var tex = Plugin.Load<Texture2D>("RoR2/Base/Nullifier/texBuffNullifiedIcon.tif");
                if (tex) Buff.iconSprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
            }
            catch { }
            ContentAddition.AddBuffDef(Buff);
            BuffVisuals.Init();

            Def = Plugin.MakeSkill("MageGeoLock", typeof(GeoLockState), "Weapon", Cooldown, "Geo-Lock",
                "Hold to preview a zone, release to pop enemies in it up in a short hop and <style=cIsUtility>Geo-Lock</style> them for 1s: they cannot move, turn or use movement skills, and take <style=cIsDamage>500% damage</style>, up to <style=cIsDamage>1000%</style> fully charged. " +
                "A tap only catches light enemies. <style=cIsUtility>Charge for 5s</style> to catch heavy enemies and roaming bosses too (portal and main bosses need a full charge and are held for just 3s), " +
                "enlarge the zone up to <style=cIsUtility>200% size</style> and extend the lock up to <style=cIsUtility>5s</style>.");
            Def.mustKeyPress = true;
            Def.isCombatSkill = true;
            Def.icon = XiColor.RecolorSprite(Plugin.IconOf("RoR2/Base/Mage/MageBodyNovaBomb.asset"));   // her Charged Nova orb, in Xi yellow
            Plugin.AddVariant(mage, mage.GetComponent<SkillLocator>().secondary, Def);

            R2API.Networking.NetworkingAPI.RegisterMessageType<GeoLockMessage>();
        }

        static float yankLimit = -1f;
        public static bool IsHeavy(CharacterBody b)
        {
            if (yankLimit < 0f)
            {
                yankLimit = 300f;
                try
                {
                    var hook = Plugin.Load<GameObject>("RoR2/Base/Loader/LoaderHook.prefab");
                    var gc = hook ? hook.GetComponent<RoR2.Projectile.ProjectileGrappleController>() : null;
                    if (gc) yankLimit = gc.yankMassLimit;
                }
                catch { }
                Plugin.Log.LogInfo("Geo-Lock heavy/light mass limit (Loader's yank limit): " + yankLimit);
            }
            float mass = b.characterMotor ? b.characterMotor.mass : (b.rigidbody ? b.rigidbody.mass : 100f);
            return mass > yankLimit;
        }

        public static float ZoneRadius(float charge) => Radius * (1f + ZoneBonus * charge);

        // Server: lock every eligible enemy inside the zone.
        public static void Apply(GameObject owner, Vector3 point, float charge)
        {
            if (!NetworkServer.active || !owner || Buff == null) return;
            var ownerBody = owner.GetComponent<CharacterBody>();
            if (!ownerBody) return;
            charge = Mathf.Clamp01(charge);
            float radius = ZoneRadius(charge);
            var seen = new HashSet<CharacterBody>();
            int locked = 0;
            foreach (var c in Physics.OverlapSphere(point, radius, LayerIndex.entityPrecise.mask, QueryTriggerInteraction.Collide))
            {
                var hb = c.GetComponent<HurtBox>();
                var hc = hb ? hb.healthComponent : null;
                var body = hc ? hc.body : null;
                if (!body || !hc.alive || !seen.Add(body)) continue;
                if (body.teamComponent.teamIndex == ownerBody.teamComponent.teamIndex) continue;

                // Loader logic: bodies over the grapple hook's yank mass limit are heavy. Bosses are never affected.
                // Portal and main (teleporter) bosses: only a full charge, and only for 3s. Roaming bosses are just heavy enemies.
                bool boss = body.isBoss;
                if (boss && charge < 0.98f) continue;
                if (!boss && IsHeavy(body) && charge < 0.98f) continue;

                float dur = boss ? BossLock : Mathf.Lerp(LockMin, LockMax, charge);
                body.AddTimedBuff(Buff, dur);
                var held = body.GetComponent<GeoLockedBody>() ?? body.gameObject.AddComponent<GeoLockedBody>();
                held.Lock(new Vector3(Random.Range(-1f, 1f) * 3f, Random.Range(7f, 10f), Random.Range(-1f, 1f) * 3f));   // a short hop in a random direction
                hc.TakeDamage(new DamageInfo
                {
                    attacker = owner,
                    damage = ownerBody.damage * Mathf.Lerp(DamageMin, DamageMax, charge),
                    position = body.corePosition,
                    crit = false,
                    procCoefficient = 0.5f,
                    damageType = DamageType.Generic,
                    damageColorIndex = DamageColorIndex.Default
                });
                locked++;
            }
            // The Alloy Worship Unit's ground knock-up burst, in dark Xi yellow, fitted to the zone.
            var fx = LaunchFx ?? Plugin.Load<GameObject>("RoR2/Base/RoboBallBoss/RoboBallBossDelayKnockupEffect.prefab");
            // One flat copy of the burst stretched across the zone (ground plane only), matching the zone's radius.
            try
            {
                if (fx)
                {
                    Vector3 p0 = point;
                    if (Physics.Raycast(point + Vector3.up * 4f, Vector3.down, out var g0, 20f, LayerIndex.world.mask, QueryTriggerInteraction.Ignore)) p0 = g0.point;
                    var inst = Object.Instantiate(fx, p0 + Vector3.up * 0.1f, Quaternion.identity);
                    foreach (var c0 in inst.GetComponentsInChildren<Component>(true)) if (c0 is EffectComponent || c0 is VFXAttributes || c0 is DestroyOnTimer) Object.Destroy(c0);
                    // measure the effect's natural radius, then stretch x/z to the zone radius and keep it flat
                    float ext = 0f; bool any = false; Bounds bb = default;
                    foreach (var rd in inst.GetComponentsInChildren<Renderer>(true)) { if (!any) { bb = rd.bounds; any = true; } else bb.Encapsulate(rd.bounds); }
                    if (any) ext = Mathf.Max(bb.extents.x, bb.extents.z);
                    float s = ext > 0.05f ? radius / ext : radius / 4f;
                    inst.transform.localScale = new Vector3(s, 1f, s);
                    foreach (var ps in inst.GetComponentsInChildren<ParticleSystem>(true)) { var m0 = ps.main; m0.scalingMode = ParticleSystemScalingMode.Hierarchy; ps.Play(); }
                    Object.Destroy(inst, 4f);
                }
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Geo-Lock launch fx: " + e.Message); }
            Plugin.Log.LogInfo("Geo-Lock cast: charge=" + charge.ToString("0.00") + " radius=" + radius.ToString("0.0") + " locked=" + locked);
        }
    }

    // Holds a body in place while it has the Geo-Lock debuff (server side).
    public class GeoLockedBody : MonoBehaviour
    {
        CharacterBody body; CharacterMotor motor; CharacterDirection dir; Rigidbody rb;
        Vector3 pos; bool locked;

        void Awake() { body = GetComponent<CharacterBody>(); motor = GetComponent<CharacterMotor>(); dir = GetComponent<CharacterDirection>(); rb = GetComponent<Rigidbody>(); }

        float launchTimer;
        public void Lock(Vector3 launch)
        {
            locked = true; launchTimer = 0.35f;
            if (motor) { motor.Motor.ForceUnground(); motor.velocity = launch; }
            else if (rb && !rb.isKinematic) rb.velocity = launch;
        }

        void FixedUpdate()
        {
            if (!locked) return;
            if (!body || !body.HasBuff(GeoLockSkill.Buff)) { locked = false; return; }
            if (body.inputBank) body.inputBank.moveVector = Vector3.zero;
            if (dir) dir.moveVector = Vector3.zero;
            if (launchTimer > 0f) { launchTimer -= Time.fixedDeltaTime; pos = transform.position; return; }   // the hop is free; then they hang in place
            if (motor)
            {
                motor.velocity = Vector3.zero;
                motor.rootMotion = Vector3.zero;
                if (motor.Motor) motor.Motor.SetPosition(pos);
            }
            else if (rb && !rb.isKinematic) { rb.velocity = Vector3.zero; rb.angularVelocity = Vector3.zero; rb.position = pos; }
        }
    }

    public class GeoLockMessage : INetMessage
    {
        NetworkInstanceId netId; Vector3 point; float charge;
        public GeoLockMessage() { }
        public GeoLockMessage(GameObject owner, Vector3 point, float charge)
        { netId = owner.GetComponent<NetworkIdentity>().netId; this.point = point; this.charge = charge; }
        public void Serialize(NetworkWriter w) { w.Write(netId); w.Write(point); w.Write(charge); }
        public void Deserialize(NetworkReader r) { netId = r.ReadNetworkId(); point = r.ReadVector3(); charge = r.ReadSingle(); }
        public void OnReceived()
        {
            if (!NetworkServer.active) return;
            var obj = Util.FindNetworkObject(netId);
            if (obj) GeoLockSkill.Apply(obj, point, charge);
        }
    }

    // Hold: a ground zone preview follows the aim point and grows with charge. Release: cast.
    public class GeoLockState : BaseSkillState
    {
        GameObject indicator, chargeFx, areaPreview;
        float handTimer;
        float oldPenalty;
        LineRenderer ring;
        const int RingPoints = 72;
        float charge;
        Vector3 point;

        public override void OnEnter()
        {
            base.OnEnter();
            if (isAuthority && false)
            {
                // (the white ring line was removed; the area preview below is all that shows)
                indicator = new GameObject("GeoLockRing");
                ring = indicator.AddComponent<LineRenderer>();
                ring.loop = true; ring.useWorldSpace = true; ring.positionCount = RingPoints;
                ring.widthMultiplier = 0.25f; ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var src = Plugin.Load<Material>("RoR2/DLC1/MajorAndMinorConstruct/matMajorConstructBeam.mat");
                if (src)
                {
                    var m = new Material(src);
                    foreach (var p in new[] { "_TintColor", "_Color" }) if (m.HasProperty(p)) m.SetColor(p, Color.white);
                    ring.sharedMaterial = m;
                }
                ring.startColor = ring.endColor = Color.white;
            }
            if (isAuthority)
            {
                try
                {
                    var tmpl = EntityStateCatalog.InstantiateState(typeof(EntityStates.Treebot.Weapon.AimMortar2)) as EntityStates.AimThrowableBase;
                    var pf = tmpl != null ? tmpl.endpointVisualizerPrefab : null;
                    if (pf) { areaPreview = Object.Instantiate(pf); }
                    else Plugin.Log.LogWarning("Geo-Lock: REX area preview prefab not found, using ring");
                }
                catch (System.Exception e) { Plugin.Log.LogWarning("Geo-Lock area preview: " + e.Message); }
            }
            UpdatePreview();
            Play("PrepWall", "PrepWall.playbackRate", GeoLockSkill.ChargeTime);   // the Ice Wall's hold pose
            XiCastFx.Hands(FindModelChild("MuzzleLeft"), FindModelChild("MuzzleRight"), 1f);
            // Slowed while charging, like the Nova Bomb.
            if (characterMotor) { oldPenalty = characterMotor.walkSpeedPenaltyCoefficient; characterMotor.walkSpeedPenaltyCoefficient = 0.4f; }
        }

        bool Play(string state, string rate, float duration)
        {
            var a = GetModelAnimator();
            if (!a) return false;
            foreach (var layer in new[] { "Gesture, Additive", "Gesture, Override" })
            {
                int li = a.GetLayerIndex(layer);
                if (li < 0 || !a.HasState(li, Animator.StringToHash(state))) continue;
                bool hasRate = false;
                foreach (var pr in a.parameters) if (pr.name == rate) hasRate = true;
                if (hasRate) PlayAnimation(layer, state, rate, duration); else PlayAnimation(layer, state);
                return true;
            }
            return false;
        }

        void UpdatePreview()
        {
            charge = Mathf.Clamp01(fixedAge / GeoLockSkill.ChargeTime);
            var ray = GetAimRay();
            int mask = LayerIndex.world.mask;
            point = ray.origin + ray.direction * GeoLockSkill.Range;
            if (Physics.Raycast(ray, out var hit, GeoLockSkill.Range, mask, QueryTriggerInteraction.Ignore)) point = hit.point;
            else if (Physics.Raycast(point + Vector3.up * 5f, Vector3.down, out hit, 60f, mask, QueryTriggerInteraction.Ignore)) point = hit.point;
            if (areaPreview)
            {
                areaPreview.transform.position = point;
                areaPreview.transform.localScale = Vector3.one * GeoLockSkill.ZoneRadius(charge);
            }
            if (ring)
            {
                float r = GeoLockSkill.ZoneRadius(charge);
                for (int i = 0; i < RingPoints; i++)
                {
                    float a = i * Mathf.PI * 2f / RingPoints;
                    var p = point + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                    if (Physics.Raycast(p + Vector3.up * 8f, Vector3.down, out var h, 24f, mask, QueryTriggerInteraction.Ignore)) p = h.point;
                    ring.SetPosition(i, p + Vector3.up * 0.15f);
                }
            }
        }

        public override void FixedUpdate()
        {
            base.FixedUpdate();
            if (!isAuthority) return;
            UpdatePreview();
            handTimer -= Time.fixedDeltaTime;
            if (handTimer <= 0f) { handTimer = 0.7f; XiCastFx.Hands(FindModelChild("MuzzleLeft"), FindModelChild("MuzzleRight"), Mathf.Lerp(0.8f, 1.6f, charge)); }
            if (!inputBank.skill2.down)
            {
                Plugin.Log.LogInfo("Geo-Lock released: charge=" + charge.ToString("0.00") + " at " + point);
                if (NetworkServer.active) GeoLockSkill.Apply(gameObject, point, charge);
                else new GeoLockMessage(gameObject, point, charge).Send(R2API.Networking.NetworkDestination.Server);
                Play("FireWall", "FireWall.playbackRate", 0.4f);   // the Ice Wall's cast
                XiCastFx.Hands(FindModelChild("MuzzleLeft"), FindModelChild("MuzzleRight"), 1.8f);
                outer.SetNextStateToMain();
            }
        }

        public override void OnExit()
        {
            if (indicator) Object.Destroy(indicator);
            if (areaPreview) Object.Destroy(areaPreview);
            if (chargeFx) Object.Destroy(chargeFx);
            if (characterMotor) characterMotor.walkSpeedPenaltyCoefficient = oldPenalty;
            base.OnExit();
        }

        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.PrioritySkill;
    }
}
