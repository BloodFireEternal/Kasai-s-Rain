using EntityStates;
using R2API;
using R2API.Networking;
using R2API.Networking.Interfaces;
using RoR2;
using RoR2.Skills;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

namespace SkillPack
{
    // Engineer special alt, replaces the turret. Each cast places 3 small copies of the mobile (walking) turret
    // side by side, up to 6 out at once. They use the mobile turret's own AI, so they follow and fight like it.
    public static class SwarmSkill
    {
        public static SkillDef Def;
        public static GameObject MiniBody, MiniMaster;

        public const int PerCast = 3, MaxMinis = 6;
        public const float DamageScale = 0.4f;       // 40% of the sentry's damage (doubled)
        public const float AttackSpeedScale = 0.5f;  // half the mobile sentry's attack speed
        public const float HealthScale = 0.5f;       // half a turret's HP
        public const float ModelScale = 1f / 3f;     // a third the size of a regular turret
        public const float AnimSpeed = 2.2f;         // legs look quick, to make up for the small size (movement speed is unchanged)
        public const float Spacing = 1.6f;

        public static void Register()
        {
            var engi = Plugin.LoadBody("Prefabs/CharacterBodies/EngiBody");
            if (!engi) { Plugin.Log.LogError("EngiBody not found, Swarm not added."); return; }

            // Same cooldown and icon as the mobile turret special.
            var walker = Plugin.Load<SkillDef>("RoR2/Base/Engi/EngiBodyPlaceWalkerTurret.asset");
            Def = Plugin.MakeSkill("EngiSwarm", typeof(PlaceSwarmState), "Weapon", walker ? walker.baseRechargeInterval : 25f,
                "Swarm",
                "Place <style=cIsUtility>3 mini mobile turrets</style> side by side (up to 6 at once). Each is a third the size " +
                "with <style=cIsHealth>half the health</style>, <style=cIsDamage>40% damage</style> and half the attack speed. " +
                "They inherit your items, but each hit has only a <style=cIsUtility>1 in 6</style> chance to trigger item effects.");
            if (walker) Def.icon = walker.icon;

            Plugin.AddVariant(engi, engi.GetComponent<SkillLocator>().special, Def);

            BuildMini();
            ProcScaling.Patch();
            NetworkingAPI.RegisterMessageType<SwarmPlaceMessage>();
        }

        // Clone the stock turret body/master so the mini's stats and size exist on every client.
        static void BuildMini()
        {
            var bodyPrefab = Plugin.Load<GameObject>("RoR2/Base/Engi/EngiWalkerTurretBody.prefab");
            var masterPrefab = Plugin.Load<GameObject>("RoR2/Base/Engi/EngiWalkerTurretMaster.prefab");

            MiniBody = PrefabAPI.InstantiateClone(bodyPrefab, "SwarmMiniBody", true);
            var b = MiniBody.GetComponent<CharacterBody>();
            LanguageAPI.Add("SKILLPACK_SWARM_MINI_NAME", "Swarm Turret");
            b.baseNameToken = "SKILLPACK_SWARM_MINI_NAME";
            b.baseMaxHealth *= HealthScale;   b.levelMaxHealth *= HealthScale;
            b.baseDamage *= DamageScale;      b.levelDamage *= DamageScale;
            b.baseAttackSpeed *= AttackSpeedScale;   // assumes the turret's fire state divides its duration by attackSpeedStat

            var ml = MiniBody.GetComponent<ModelLocator>();
            if (ml && ml.modelTransform) ml.modelTransform.localScale *= ModelScale;
            if (ml && ml.modelBaseTransform) ml.modelBaseTransform.localPosition *= ModelScale;   // keep the feet on the shrunken capsule

            MiniBody.AddComponent<SwarmMiniMover>();
            ContentAddition.AddBody(MiniBody);

            MiniMaster = PrefabAPI.InstantiateClone(masterPrefab, "SwarmMiniMaster", true);
            MiniMaster.GetComponent<CharacterMaster>().bodyPrefab = MiniBody;
            try
            {
                // steadier head and laser: the AI turns its aim slowly and smoothly instead of snapping around
                foreach (var ai in MiniMaster.GetComponents<RoR2.CharacterAI.BaseAI>())
                { ai.aimVectorDampTime = Mathf.Max(ai.aimVectorDampTime, 0.25f); ai.aimVectorMaxSpeed = Mathf.Min(ai.aimVectorMaxSpeed, 120f); }
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Swarm aim damping: " + e.Message); }
            ContentAddition.AddMaster(MiniMaster);
        }
    }

    // The minis' "disadvantage" gate: every hit by a mini has only a 1 in 6 chance of counting for item effects.
    // When it passes, the item then rolls its own chance as normal; when it fails the hit procs nothing.
    public static class ProcScaling
    {
        public const float Gate = 1f / 6f;

        public static void Patch()
        {
            var harmony = new HarmonyLib.Harmony("com.bloodfireeternal.skillpack.proc");
            var prefix = new HarmonyLib.HarmonyMethod(typeof(ProcScaling).GetMethod(nameof(Prefix),
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic));
            // Patch whichever name this game version uses (only the first match of each pair, so it is not scaled twice).
            PatchFirst(harmony, prefix, "ProcessHitEnemy", "OnHitEnemy");
            PatchFirst(harmony, prefix, "ProcessHitAll", "OnHitAll");
        }

        static void PatchFirst(HarmonyLib.Harmony harmony, HarmonyLib.HarmonyMethod prefix, params string[] names)
        {
            const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            foreach (var n in names)
            {
                var m = typeof(GlobalEventManager).GetMethod(n, all);
                if (m == null) continue;
                harmony.Patch(m, prefix: prefix);
                return;
            }
            Plugin.Log.LogWarning("Swarm: no proc hook found (" + string.Join("/", names) + "), item procs are not scaled.");
        }

        static void Prefix(DamageInfo damageInfo)
        {
            if (damageInfo != null && damageInfo.attacker && damageInfo.attacker.GetComponent<SwarmMiniMover>())
                { if (Random.value > Gate) damageInfo.procCoefficient = 0f; }
        }
    }

    // Moves a mini smoothly toward a target. The server drives it; the body is kinematic and hovers.
    // Runs on each mini: shrinks the walking capsule to match the smaller model and speeds up the leg animation.
    public class SwarmMiniMover : MonoBehaviour
    {
        bool done;

        void FixedUpdate()
        {
            if (done) return;
            done = true;
            try
            {
                var motor = GetComponent<CharacterMotor>();
                if (motor && motor.Motor)
                    motor.Motor.SetCapsuleDimensions(motor.Motor.Capsule.radius * SwarmSkill.ModelScale,
                        motor.Motor.Capsule.height * SwarmSkill.ModelScale, motor.Motor.Capsule.center.y * SwarmSkill.ModelScale);
                var ml = GetComponent<ModelLocator>();
                var anim = ml && ml.modelTransform ? ml.modelTransform.GetComponent<Animator>() : null;
                if (anim) anim.speed = SwarmSkill.AnimSpeed;
                if (ml && ml.modelTransform)
                    foreach (var aa in ml.modelTransform.GetComponentsInChildren<AimAnimator>(true))
                    { aa.smoothTime = Mathf.Max(aa.smoothTime, 0.3f); aa.raisedApproachSpeed = Mathf.Min(aa.raisedApproachSpeed, 120f); aa.loweredApproachSpeed = Mathf.Min(aa.loweredApproachSpeed, 120f); }
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Swarm mini setup failed: " + e.Message); }
        }
    }

    // Lives on the Engineer's body (server): remembers the minis so the cap of 6 can be kept.
    public class SwarmTracker : MonoBehaviour
    {
        public readonly List<CharacterMaster> minis = new List<CharacterMaster>();

        public void Place(Vector3 center, Vector3 right)
        {
            var body = GetComponent<CharacterBody>();
            minis.RemoveAll(m => !m);
            // Over the cap: remove the oldest ones to make room.
            while (minis.Count + SwarmSkill.PerCast > SwarmSkill.MaxMinis && minis.Count > 0)
            {
                var old = minis[0]; minis.RemoveAt(0);
                if (old) old.TrueKill();
            }
            for (int i = 0; i < SwarmSkill.PerCast; i++)
            {
                Vector3 p = center + right * ((i - (SwarmSkill.PerCast - 1) * 0.5f) * SwarmSkill.Spacing);
                var m = new MasterSummon
                {
                    masterPrefab = SwarmSkill.MiniMaster,
                    position = p,
                    rotation = body.gameObject.transform.rotation,
                    summonerBodyObject = gameObject,
                    ignoreTeamMemberLimit = true,
                    inventoryToCopy = body.inventory,
                    useAmbientLevel = true
                }.Perform();
                if (m) minis.Add(m);
            }
        }
    }

    // Places the three minis where the Engineer is aiming, on the ground, in a row across her view.
    public class PlaceSwarmState : BaseState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            if (isAuthority)
            {
                Ray aim = GetAimRay();
                Vector3 point = aim.origin + aim.direction * 8f;
                if (Physics.Raycast(aim, out var hit, 30f, LayerIndex.world.mask, QueryTriggerInteraction.Ignore)) point = hit.point;
                if (Physics.Raycast(point + Vector3.up * 3f, Vector3.down, out var ground, 20f, LayerIndex.world.mask, QueryTriggerInteraction.Ignore))
                    point = ground.point + Vector3.up * 0.3f;
                Vector3 flat = new Vector3(aim.direction.x, 0f, aim.direction.z).normalized;
                Vector3 right = Vector3.Cross(Vector3.up, flat);
                if (NetworkServer.active) Place(gameObject, point, right);
                else new SwarmPlaceMessage(gameObject, point, right).Send(NetworkDestination.Server);
            }
            outer.SetNextStateToMain();
        }

        public static void Place(GameObject owner, Vector3 point, Vector3 right)
        {
            var tracker = owner.GetComponent<SwarmTracker>() ?? owner.AddComponent<SwarmTracker>();
            tracker.Place(point, right);
        }

        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Skill;
    }

    // Client to server: place the minis here.
    public class SwarmPlaceMessage : INetMessage
    {
        NetworkInstanceId netId; Vector3 point, right;

        public SwarmPlaceMessage() { }
        public SwarmPlaceMessage(GameObject owner, Vector3 point, Vector3 right)
        { netId = owner.GetComponent<NetworkIdentity>().netId; this.point = point; this.right = right; }

        public void Serialize(NetworkWriter w) { w.Write(netId); w.Write(point); w.Write(right); }
        public void Deserialize(NetworkReader r) { netId = r.ReadNetworkId(); point = r.ReadVector3(); right = r.ReadVector3(); }

        public void OnReceived()
        {
            if (!NetworkServer.active) return;
            var obj = Util.FindNetworkObject(netId);
            if (obj) PlaceSwarmState.Place(obj, point, right);
        }
    }
}
