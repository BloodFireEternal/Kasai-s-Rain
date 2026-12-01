# RoR2 Skill Pack: design

Assumption to confirm: "Sow" is for REX (seed + burrow fits the plant theme). Say so if it is meant for another survivor.

## 1. Drone (Engineer, Special alt, replaces the sentry)
- Spawns one drone that follows the Engineer and is always active. It is not placed and never goes idle.
- Stats: 50% damage of the sentry, 2x the attack interval (half the attack speed).
- Pressing the Special key again triggers Overclock: all of the Engineer's drones and turrets get 2x damage and 2x attack speed for 15s.
- Cooldown is 30s from activation, so the boost is down for the last 15s.
- If the drone dies, it respawns when the skill is next used (or after a short delay).

## 2. Cargo Lift (Loader, Special alt, replaces the pylon)
- Throws the existing pylon model as a magnetic projectile. It floats in place where it lands.
- It locks onto one large (Golem-class or bigger), non-stationary enemy in range, so no turrets or totems.
- A lightning tether drags the target toward the device and deals damage on each tick.
- It ends when the duration expires, the target dies, or the device is destroyed.
- Suggested numbers: 8s duration, 0.25s ticks at 60% damage per tick, pull force scaled to target mass, 18s cooldown.

## 3. Sow / Reap (REX, Utility alt)
One skill in two halves. After planting, the utility slot swaps to the second half until it is used.
- **Sow** (press 1): plants a seed at your feet. The icon and name then change to Reap.
- **Reap** (press 2): the burrow half. It deals AoE damage where you are, then returns you to the seed and deals AoE damage there too.
- Sow does not start the cooldown. It starts when Reap ends, and the slot goes back to Sow.
- The seed expires after 10s if unused.
- Suggested numbers: 350% damage AoE at each end, radius 10m, 8s cooldown.

All numbers above are my suggestions, so tune them as you like.

## 4. Expunge (Void Fiend, replaces the Corrupted form)
- Takes the place of the Corrupt/transform special.
- Detonates a void explosion around you, like the Void Reaver's, but with normal damage and no instant-kill (it avoids the VoidDeath damage type).
- Suggested numbers: 800% damage, 18m radius, 12s cooldown.

## 5. Bol-T (MUL-T, secondary)
- Hold to charge a shock beam, release to fire at the target in front of you, mid range (35m).
- Chains up to 5 targets per 20% charge: 5, 10, 15, 20, or 25 targets at full charge.
- 300% damage per target, chain range 18m.

## 6. Magnitude (Artificer, special)
- Hold to "pull the electricity apart". Releasing early cancels it.
- After 3s of charge, a lightning bolt strikes a random enemy within 80m for 2500% damage in a 14m radius.

## 7. Explosive Bolt (Huntress, secondary)
- A bolt that explodes on impact: 450% damage, 9m radius, 3s cooldown per charge, 3 max charges.
- Uses a cloned Artificer firebolt as a stand-in projectile.

## 8. Xi Bolt (Artificer, primary) and Xi Beam (Artificer, special)
- Placeholder designs, since no details were given.
- Xi Bolt: a fast energy bolt, 220% damage, fires about every 0.35s.
- Xi Beam: hold to channel a beam, 150% damage every 0.1s for up to 4s, 45m range, 10s cooldown.

## 9. Xi Barrier (Artificer, secondary)
- Press to generate a temporary barrier (the game's decaying barrier health) equal to 40% of max health, 8s cooldown.
- Numbers are placeholders, since only "activatable barrier generation" was specified.

## 10. Mining Pod (Captain, special)
- Assumed survivor and slot, since neither was given.
- Drops a pod that can dig up one random chest per use, up to 2 uses per pod, then it is spent.
- Chest pool: small chest, large chest, and the damage, healing and utility category chests.
- 60s cooldown is a placeholder. Dug-up chests cost gold as written.

## 11. Orbital Barrage (Captain, utility)
- Assumed survivor and slot, since neither was given.
- Like Huntress's Arrow Rain, but red-orange: mark an area (12m radius), and for 5s a constant barrage of bolts lands at random points inside it.
- A bolt lands every 0.1s for 150% damage in a 3m radius, 20s cooldown. Numbers are placeholders.
