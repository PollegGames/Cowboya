# Morality: audit (2026-12-09)

## What moves morality
- Saving a robot: +1. Killing a robot (not an ally): -1 (`FactoryManager`).
- Kept between levels by `PlayerRunStats.Morality` and now between deaths (Continue). Play (new run) resets it.

## What still reads it (before this change)
- Map generation: random POI room weights (`POIRoomTypeSelector`).
- Victory targets: negative morality adds one to a target (`VictorySetup`).
- Evil Boss replaces the Boss at morality <= -1 (`EvilBossRules`).
- Security camera: player seen at <= -10 raises Wanted in its room.
- No robot brain used morality, and robot memory did not store it.

## Lost compared with the legacy `main` branch
- Workers fled a player at morality <= -5 (`LowMoralityPlayerTriggerHandler`, `Worker_FleePlayer`).
- Enemies did not punch a player at morality > 5 unless the alarm was Wanted (`EnemyPunchAttack`).
  Not brought back: to decide.

## Added
- Each robot's memory keeps the morality it saw (`RobotMemorySnapshotNew.PlayerMorality`); the brain plans with it.
- Workers flee a player coming within 5 units at morality <= -10 (`RobotMoralitySensor`, Workers have no
  perception zone).
- Reception guard (all levels now, before only Level_3): falls asleep when the player comes; at <= -5 he stays
  awake and defends his post; at <= -10 he raises the alarm (Wanted) in his room, like the camera.
- Thresholds in `RobotMoralityRules`.
