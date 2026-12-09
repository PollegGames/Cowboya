# Robot spawn and despawn: review (2026-12-09)

Low priority. Nothing changed in code: this note describes the current paths and proposes one system.

## Current paths
| What | Where | How |
|------|-------|-----|
| Workers, Worker Spawners, Security Guards, Boss, Reception guards, room robots | `EnemiesSpawner` (CreateX / SpawnX, ~1200 lines) | `ObjectPool.Get`, then `Wake` |
| Followers (alarm) | `EnemiesSpawner.CreateAndSpawnFollowerGuard`, called by the spawning machines | pool |
| Stuck robot | `RobotBodyMaintenance` | releases it to the pool and asks `RobotRespawnService` for a new Worker at a random point (never for the Boss or an ally) |
| Dead robot | stays as a corpse; the Collector robot carries it away (`DeadRobotCollectable`) | pool / destroy |
| Allies (saved robots) | `RobotAllyRunRestorer` + `EnemiesSpawner.SpawnAlly`, roster in `RobotAllyRunRoster` | pool, but never released when stuck |
| Evil Boss | `EnemiesSpawner.CreateEvilBossInstance` | `Instantiate` (not pooled) |

## Problems
- Several entry points, each with its own rules (who may respawn, where, how many). Nothing keeps a target
  population per role: a stuck Worker is replaced at a random point, a killed one is not.
- Despawn reasons (stuck, dead, collected, released ally, level unloaded) are not distinguished in one place,
  so allies and the Boss need special cases in `RobotBodyMaintenance`.
- `EnemiesSpawner` mixes enemies and allies (`IEnemiesSpawner`, `IAllySpawner`) and level setup.

## Proposal
One `RobotPopulation` service per level:
- `Spawn(role, side, place, reason)` and `Despawn(robot, reason)` are the only ways in and out; every current
  path calls them.
- A registry of live robots by role and side (enemy / ally), with a target count per role from the level config.
  Replacement rules live in one table: stuck enemy Worker = replace at its home; killed = not replaced;
  Boss and allies = never replaced.
- Allies keep their own spawn (`RobotAllyRunRestorer`) but go through the same registry, so counts and
  despawn reasons stay coherent.
- `EnemiesSpawner` keeps only level setup (which robots at level start) and delegates to the service.

Suggested order: registry and reasons first (no behaviour change), then move each path, then the table.

## Done (2026-12-09)
The proposal is implemented in three commits (registry, routing, rule table).

- **`RobotPopulation`** (`Assets/Scripts/Robots/Population/`): one per level, created by `EnemiesSpawner.Initialize`
  and reachable as `RobotPopulation.Current`; cleared as `LevelUnloaded` when the spawner is destroyed.
  Registry of live robots by role and side (`RobotSide.Enemy` / `Ally`) with their home waypoint and spawn reason.
  `Spawn(role, side, place, reason)` builds through `IRobotSpawnHost` (the `EnemiesSpawner`) and registers;
  `Despawn(robot, reason)` takes the robot out, counts the reason, spawns the replacement, then releases the body
  (only for `Stuck` and `Collected`; a killed robot stays as a corpse).
- **Despawn reasons**: `Stuck` (`RobotBodyMaintenance`), `Dead` (caught from `RobotStateController.OnStateChanged`),
  `Collected` (Collector machine, `SpawnRobotCollectorController.ReleaseCompletedTarget`), `ReleasedAlly`
  (`RobotAllyController.ReleaseAlly`, the robot changes side and stays), `LevelUnloaded`.
- **Paths routed**: `SpawnEnemyAtRandom` / `RobotRespawnService`, `SpawnBossAtRandom`, `CreateAndSpawnFollowerGuard`
  (`Alarm`), `CreateAndSpawnSecurityGuard` (`SecurityMachine`), `SpawnAlly` / `RobotAllyRunRestorer`
  (`AllyRestored`) go through `Spawn`. The level setup (`CreateX` + `SpreadEnemies`, reception guards,
  `SpawnBossAtEnd`, the Evil Boss from `CreateEvilBossInstance`) still builds its robots in two phases and registers
  each one when it wakes (`Track`). A robot saved during the level changes side (`ChangeSide`).
- **Rule table** (`RobotReplacementRules`): stuck enemy Worker = replaced at its home (random point when it has
  none); other stuck enemies = a Worker at a random point (today's rule, kept); killed / collected / released /
  unloaded = not replaced; Boss and allies = never replaced and never sent to the pool when stuck (they stay and
  re-plan, the guards of `RobotBodyMaintenance` now read the table).
- **Only gameplay change**: a stuck Worker comes back at its own work point instead of a random one.
- Tests: `RobotPopulationTests`, `RobotPopulationSpawnerTests`, `RobotReplacementRulesTests` (Edit Mode).

Not done / open:
- No target count per role from the level config yet: replacement is per event (stuck), not a refill.
- Robots built by the machines (flying Collector, Worker Collectors from the garage) are not registered.
- Should another stuck enemy (guard, Follower) come back as itself at its post instead of as a Worker?
- Without a population (scene set up by hand, tests) `RobotBodyMaintenance` keeps the old direct path.
- Not checked in game yet.
