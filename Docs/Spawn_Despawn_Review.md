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
