# UNOTH Enemy Expansion - Validation Checklist

## Fast local checks

1. Open `Orgate`, enter Play Mode, collect Lamp and approach a Brown/Red/Green spider.
2. Point the lamp toward it, then turn away. It should avoid only the illuminated cone.
3. Light a dungeon torch. A regular spider should retreat while a nearby Mother cancels that fear.
4. Hit a regular spider. Confirm the short stop, hurt frame, spatial shriek and low-health flee.
5. Let Red/Black land three bites inside five seconds. Poison should begin only on the third buildup hit.
6. Let Green web the player. Movement should lock for about 2.25 seconds and nearby enemies should prefer that player.
7. Hit a neutral White spider. Confirm permanent aggro, teleport, magic projectile and multi-player close AoE.
8. Observe Mother egg spawning. Active children must stay capped and White must never hatch.
9. Check Goblin pack alert, Sword damage (2), Bow projectile (1) and Staff healing a living wounded ally.
10. Leave Cyclops smash radius during wind-up, then remain inside on a second attempt. It should deal 2 and stun once.
11. Strike Spikes Demon while armored (zero health loss), make it charge into a configured wall, then strike only its visible weak point.
12. Die while carrying Backpack plus five real pickups. Exactly those items should drop radially, inventory should become empty, then the same player object should respawn at its captured initial Orgate spawn with 5 hearts.

## Two-client / Master migration checks

1. Host and join with a second client; keep both players inside one enemy's detection radius.
2. Confirm only Master changes health, poison ticks, resolves projectiles, lays eggs and heals enemies.
3. Confirm remote clients see melee attacks, hurt reactions, shrieks, teleports, projectiles, deaths and respawns.
4. Transfer Master ownership by disconnecting the host. Existing enemies must resume authority on the new Master without double damage.
5. Kill one player on the non-Master client. Confirm item drops happen once and teleport is applied by that player's owner.
6. Join late and verify no historical hurt shrieks replay and the current health/status state is correct.

## Tuning locations

- General AI and melee: `EnemyAIController`
- Spider fear/flee/status buildup: `EnemyBehaviorProfile`
- Poison ticks and player locks: `PlayerStatusController`
- Web/arrow/magic payloads: `EnemyRangedAttack` and `EnemyProjectile`
- White, Mother, Cyclops and Spikes specials: their focused ability components
- Respawn delay/grace/drop delay: `PlayerDeathRespawn`
