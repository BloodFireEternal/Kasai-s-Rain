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
    // Engineer special alt, replaces the turret.
    // Three small passive mini-turrets that auto-spawn, each on its own 20s respawn timer.
    // The skill button is only a command: it toggles all minis between Follow and Stationary.
    public static class SwarmSkill
    {
        public static SkillDef Def;
        public static GameObject MiniBody, MiniMaster;

        public const int Count = 3;
        public const float RespawnTime = 20f;      // after a mini is destroyed, and before the first ones appear in a run
        public const float DamageScale = 0.2f;     // 20% of a normal turret's damage
        public const float AttackSpeedScale = 3f;  // 3x attack speed
        public const float HealthScale = 0.5f;     // half a turret's HP
        public const float ModelScale = 1f / 3f;   // a third the size of a regular turret

        public static void Register()
        {
            var engi = Plugin.LoadBody("Prefabs/CharacterBodies/EngiBody");
            if (!engi) { Plugin.Log.LogError("EngiBody not found, Swarm not added."); return; }

            Def = Plugin.MakeSkill("EngiSwarm", typeof(SwarmCommandState), "Weapon", 0.5f,
                "Swarm",
                "Three small <style=cIsDamage>mini-turrets</style> deploy automatically (20s to rebuild if destroyed). " +
                "Each has <style=cIsHealth>half the health</style> of a turret and deals <style=cIsDamage>20% damage</style> " +
                "at <style=cIsDamage>3x attack speed</style>. Press to command them to " +
                "<style=cIsUtility>Follow</style> you or hold <style=cIsUtility>Stationary</style>.");

            // Reuse the icon of the Engineer's existing turret skill instead of making a new one.
            var special = engi.GetComponent<SkillLocator>().special;
            var existing = special.skillFamily.variants;
            if (existing.Length > 0 && existing[0].skillDef) Def.icon = existing[0].skillDef.icon;

            Plugin.AddVariant(engi, special, Def);

            BuildMini();
            ProcScaling.Patch();
            NetworkingAPI.RegisterMessageType<SwarmToggleMessage>();

            CharacterBody.onBodyStartGlobal += body =>
            {
                if (!NetworkServer.active || !body.name.StartsWith("EngiBody")) return;
                if (!body.GetComponent<SwarmController>()) body.gameObject.AddComponent<SwarmController>();
            };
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
            // The mobile turret's own AI would wander after the Engineer; the Swarm drives movement and shooting itself.
            foreach (var ai in MiniMaster.GetComponents<RoR2.CharacterAI.BaseAI>()) Object.DestroyImmediate(ai, true);
            foreach (var d in MiniMaster.GetComponents<RoR2.CharacterAI.AISkillDriver>()) Object.DestroyImmediate(d, true);
            ContentAddition.AddMaster(MiniMaster);
        }
    }

    // Copied item effects are a third as effective on minis: each hit's proc coefficient is divided by 3.
    // With 3x attack speed, the total on-hit proc rate then matches one normal turret.
    public static class ProcScaling
    {
        public const float ProcScale = 1f / 3f;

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
                damageInfo.procCoefficient *= ProcScale;
        }
    }

    // Moves a mini smoothly toward a target. The server drives it; the body is kinematic and hovers.
    // Runs on the mobile (walking) turret body: walks to the slot it is given using the turret's own legs and
    // animations, shoots the nearest enemy it can see, and holds still when there is no slot to walk to.
    public class SwarmMiniMover : MonoBehaviour
    {
        public Vector3 target;
        public bool hasTarget;
        const float Arrive = 0.6f, TeleportDistance = 70f, SightRange = 45f;
        CharacterBody body;
        CharacterMotor motor;
        bool resized;

        void Awake() { body = GetComponent<CharacterBody>(); motor = GetComponent<CharacterMotor>(); }

        // Shrink the walking capsule to match the shrunken model, so it stands on the ground at its new size.
        void Resize()
        {
            resized = true;
            try
            {
                var cap = GetComponent<CapsuleCollider>();
                if (motor && motor.Motor)
                    motor.Motor.SetCapsuleDimensions(motor.Motor.Capsule.radius * SwarmSkill.ModelScale,
                        motor.Motor.Capsule.height * SwarmSkill.ModelScale, motor.Motor.Capsule.center.y * SwarmSkill.ModelScale);
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Swarm mini resize failed: " + e.Message); }
        }

        void FixedUpdate()
        {
            if (!resized) Resize();
            if (!NetworkServer.active || !body || !body.inputBank) return;

            Vector3 move = Vector3.zero;
            if (hasTarget)
            {
                Vector3 to = target - transform.position;
                if (to.sqrMagnitude > TeleportDistance * TeleportDistance)
                    TeleportHelper.TeleportBody(body, target);
                else
                {
                    to.y = 0f;
                    if (to.magnitude > Arrive) move = to.normalized;
                }
            }
            body.inputBank.moveVector = move;
            var dir = GetComponent<CharacterDirection>();
            if (dir && move != Vector3.zero) dir.moveVector = move;

            // Shoot the nearest visible enemy with the turret's own primary.
            var search = new BullseyeSearch
            {
                teamMaskFilter = TeamMask.GetEnemyTeams(body.teamComponent.teamIndex),
                searchOrigin = body.corePosition, searchDirection = body.inputBank.aimDirection,
                maxDistanceFilter = SightRange, sortMode = BullseyeSearch.SortMode.Distance,
                filterByLoS = true, filterByDistinctEntity = true
            };
            search.RefreshCandidates();
            search.FilterOutGameObject(gameObject);
            HurtBox hb = null;
            foreach (var h in search.GetResults()) { hb = h; break; }
            if (hb)
            {
                Vector3 aim = (hb.transform.position - body.inputBank.aimOrigin).normalized;
                body.inputBank.aimDirection = aim;
                if (dir && move == Vector3.zero) dir.moveVector = new Vector3(aim.x, 0f, aim.z);
            }
            body.inputBank.skill1.PushState(hb);
        }
    }

    // Server-side. Lives on the Engineer's body and owns the 3 minis.
    public class SwarmController : MonoBehaviour
    {
        const int Front = 0, Right = 1, Left = 2;   // slot indices, also the tie-break order

        CharacterBody body;
        bool follow = true;
        readonly CharacterMaster[] minis = new CharacterMaster[SwarmSkill.Count];
        readonly float[] respawnAt = new float[SwarmSkill.Count];
        readonly int[] claim = new int[SwarmSkill.Count];            // slot each mini holds, -1 = none
        readonly Vector3[] hold = new Vector3[SwarmSkill.Count];     // Stationary position

        void Awake()
        {
            body = GetComponent<CharacterBody>();
            // Only the very first stage of a run waits for the cooldown; later stages deploy right away.
            float first = (Run.instance && Run.instance.stageClearCount == 0) ? SwarmSkill.RespawnTime : 0f;
            for (int i = 0; i < SwarmSkill.Count; i++) { respawnAt[i] = Time.time + first; claim[i] = -1; }
        }

        bool Active => body && body.skillLocator && body.skillLocator.special
                       && body.skillLocator.special.skillDef == SwarmSkill.Def;

        public void Toggle()
        {
            follow = !follow;
            for (int i = 0; i < SwarmSkill.Count; i++)
            {
                claim[i] = -1;   // Follow re-claims by proximity
                if (!follow && minis[i] && minis[i].GetBodyObject()) hold[i] = minis[i].GetBodyObject().transform.position;
            }
        }

        void FixedUpdate()
        {
            if (!NetworkServer.active || !body) return;
            if (!Active) { KillAll(); return; }

            for (int i = 0; i < SwarmSkill.Count; i++)
            {
                if (minis[i] && !minis[i].hasBody)   // destroyed: free its slot and start its rebuild timer
                {
                    minis[i] = null; claim[i] = -1; respawnAt[i] = Time.time + SwarmSkill.RespawnTime;
                }
                if (!minis[i] && Time.time >= respawnAt[i] && body.healthComponent && body.healthComponent.alive)
                    Spawn(i);
            }

            if (follow) AssignClaims();

            for (int i = 0; i < SwarmSkill.Count; i++)
            {
                var obj = minis[i] ? minis[i].GetBodyObject() : null;
                var mover = obj ? obj.GetComponent<SwarmMiniMover>() : null;
                if (!mover) continue;
                mover.target = follow && claim[i] >= 0 ? SlotPosition(claim[i]) : hold[i];
                mover.hasTarget = true;
            }
        }

        void Spawn(int i)
        {
            Vector3 at = body.corePosition + Vector3.up * 0.5f;
            var m = new MasterSummon
            {
                masterPrefab = SwarmSkill.MiniMaster,
                position = at,
                rotation = body.gameObject.transform.rotation,
                summonerBodyObject = body.gameObject,
                ignoreTeamMemberLimit = true,
                inventoryToCopy = body.inventory,
                useAmbientLevel = true
            }.Perform();
            if (!m) return;
            minis[i] = m; hold[i] = at; claim[i] = -1;
        }

        // Existing claims are kept, so a respawn takes whatever slot is left and nobody shuffles.
        // Unclaimed minis take the nearest open slot (distance, then Front/Right/Left, then mini index).
        void AssignClaims()
        {
            var used = new bool[SwarmSkill.Count];
            for (int i = 0; i < SwarmSkill.Count; i++)
                if (claim[i] >= 0 && minis[i]) used[claim[i]] = true; else claim[i] = -1;

            while (true)
            {
                int bestMini = -1, bestSlot = -1; float best = float.MaxValue;
                for (int s = 0; s < SwarmSkill.Count; s++)
                {
                    if (used[s]) continue;
                    Vector3 sp = SlotPosition(s);
                    for (int i = 0; i < SwarmSkill.Count; i++)
                    {
                        if (claim[i] >= 0 || !minis[i]) continue;
                        var obj = minis[i].GetBodyObject();
                        if (!obj) continue;
                        float d = (obj.transform.position - sp).sqrMagnitude;
                        if (d < best - 0.0001f) { best = d; bestMini = i; bestSlot = s; }
                    }
                }
                if (bestMini < 0) break;
                claim[bestMini] = bestSlot; used[bestSlot] = true;
            }
        }

        Vector3 SlotPosition(int slot)
        {
            Vector3 fwd = body.inputBank ? body.inputBank.aimDirection : body.gameObject.transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.01f) fwd = body.gameObject.transform.forward;
            fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            Vector3 c = body.corePosition;
            switch (slot)
            {
                case Front: return c + fwd * 3f + Vector3.up * 0.5f;                       // faces the front
                case Right: return c + right * 2f - fwd * 0.3f + Vector3.up * 1.2f;        // right shoulder
                default:    return c - right * 2f - fwd * 0.3f + Vector3.up * 1.2f;        // left shoulder
            }
        }

        void KillAll()
        {
            for (int i = 0; i < SwarmSkill.Count; i++)
                if (minis[i]) { minis[i].TrueKill(); minis[i] = null; claim[i] = -1; }
        }

        void OnDestroy() { if (NetworkServer.active) KillAll(); }
    }

    // Pressing the button only commands the minis. It never summons.
    public class SwarmCommandState : BaseState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            if (isAuthority)
            {
                if (NetworkServer.active)
                {
                    var c = characterBody.GetComponent<SwarmController>();
                    if (c) c.Toggle();
                }
                else new SwarmToggleMessage(characterBody.gameObject).Send(NetworkDestination.Server);
            }
            outer.SetNextStateToMain();
        }

        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Any;
    }

    // Client to server: the command button was pressed.
    public class SwarmToggleMessage : INetMessage
    {
        NetworkInstanceId netId;

        public SwarmToggleMessage() { }
        public SwarmToggleMessage(GameObject bodyObject) { netId = bodyObject.GetComponent<NetworkIdentity>().netId; }

        public void Serialize(NetworkWriter writer) { writer.Write(netId); }
        public void Deserialize(NetworkReader reader) { netId = reader.ReadNetworkId(); }

        public void OnReceived()
        {
            if (!NetworkServer.active) return;
            var obj = Util.FindNetworkObject(netId);
            if (!obj) return;
            var c = obj.GetComponent<SwarmController>();
            if (c) c.Toggle();
        }
    }
}
