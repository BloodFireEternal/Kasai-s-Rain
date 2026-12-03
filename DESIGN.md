# Swarm (Engineer, Special alt, replaces the turret)

- Three passive mini-turrets that **auto-spawn**. Each has its own **20s** respawn timer, which also runs from the start of a run (stage 1), so the first minis wait 20s.
- Each mini: **half** a turret's HP, **20%** damage, **3x** attack speed, about 60% model size, uses the turret's attack.
- Copied item effects are a third as effective: each hit's proc coefficient is divided by 3 (so with 3x attack speed, total proc rate matches one turret).
- The skill button is only a **command**: it toggles all minis between Follow and Stationary. It never summons. Icon is reused from the Engineer's existing turret skill.
- **Stationary:** each mini holds the position it had when you pressed.
- **Follow:** triangle around the Engineer, rotating with his facing: one in front, one at each shoulder. Slots are claimed by the closest mini (ties: front, right, left). Existing claims are kept, so a respawn takes the leftover slot and nobody shuffles.

Open assumptions: the turret's fire state scales with attack speed; the mini body is moved kinematically by the server and synced by the body's network transform.

# Sever (Huntress, Secondary alt)
- Throws a giant glaive (3x scale) up to 35m at 40 m/s. It brakes at a constant `a = v^2 / (2D)` to stop exactly at max range, then accelerates back toward the Huntress and is caught within 2.5m.
- If a wall is within its stopping distance, it recalculates the braking so it stops just short of the wall, then returns (no snapping). 6s lifetime safety.
- Spins and hits everything it passes through every 0.2s for 120% damage. 6s cooldown from the throw.
- Everything is reused from the base game: a scaled clone of the Laser Glaive projectile and ghost, her ThrowGlaive animation and sound, and the Laser Glaive icon.

# Mining Beacon (Captain, Beacon option)
- A beacon alongside Healing / Shocking / Equipment / Hacking, added to both beacon slots. Reuses the Hacking Beacon's pod and drop; once landed it digs instead of hacking. Uses an existing beacon icon.
- Digs 2 chests one after the other (random from the normal chest set), at **normal price** (so a Hacking Beacon next to it can open them free: the dig-and-hack combo; two pods is the risky dig-and-dig).
- Dig time scales with the chest's base cost, like the Hacking Beacon (whose hacking speed scales with the interactable's base gold cost): 10s for a small chest (placeholder base), longer for pricier ones.
- The pod has the Hacking Beacon's own range. Chests are dug up anywhere inside it, and enemies inside it slow the dig: speed = 1 / (1 + 0.15 x enemies inside the pod range), elites and bosses count 2, minimum 15%.
- 60s cooldown. The pod is spent after the second chest.

Known gaps: the pod is not attackable (by design, like the Hacking Beacon), the range is read from the game (10m, the beacon radius per the RoR2 wiki, if not found), there is no dig visual or progress readout yet, and the hack-time match is a placeholder.

# Xi Bolt (Artificer, Primary alt) and Xi Beam (Artificer, Special alt)
Both reuse base-game assets: her lightning bolt projectile (cloned and sped up), muzzle flash, lightning tracer, cast and flamethrower animations, and existing skill icons. Numbers are placeholders, since no specifics were given.
- **Xi Bolt:** a fast lightning bolt, 220% damage, fires about every 0.35s, projectile speed 120. Each hit on a target gives the Artificer **+5 armor for 10s** (stacking; each stack has its own 10s timer).
- **Xi Beam:** hold to channel a hitscan beam, 150% damage every 0.1s, 45m range, 10s cooldown that starts when the channel ends. The base channel is 4s; after that, **holding the button continues the beam, spending 10 armor per second** (one 5-armor stack every 0.5s). It ends when released or when no armor stacks remain.

# Xi Barrier (Artificer, Utility alt)
- A large barrier that blocks enemy projectiles for **3s**, **10s cooldown**. Like the Engineer's bubble shield, except it **stays around the Artificer** (attached to her body) instead of being dropped.
- Reuses the Engineer's bubble shield prefab and icon; its timing states are replaced so it lasts 3s. Size is the Engineer shield's.

# Xi colors
The Xi Bolt, Xi Beam and Xi Barrier icons and the Xi Barrier shield are recolored to the Xi Construct's colors. The hue is read at startup from the Xi Construct's own brightest emissive material (body "MegaConstructBody"), and falls back to cyan if it cannot be found. Icons are recolored on copies (hue moved, brightness kept, greys left alone); the shield's materials and particles are copied before recoloring so the Engineer's shield is unchanged. The bolt and beam visuals and the armor buff icon are not recolored yet.

Icons: Xi Bolt reuses the Artificer's Lightning Bolt icon and Xi Beam reuses her Ion Surge icon, both recolored to the Xi color (Xi Barrier reuses the Engineer's shield icon, also recolored).

# Launch Pylon (Loader, Special alt)
- A throwable jump pad. Uses the M551 Pylon's own model (cloned from its projectile) flipped upside down, plus its throw animation, throw sound and icon.
- Thrown in an arc, it lands on the ground and stays for **20s**. Friendly bodies that step on it (within 3m) are blasted **straight up about 30m** with a lightning impact effect (the shock is visual only, no damage). A body cannot be re-launched for 1s.
- 15s cooldown (placeholder). Launch height uses the game's gravity: v = sqrt(2 g h).
