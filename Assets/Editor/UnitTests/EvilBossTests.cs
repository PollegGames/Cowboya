using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public class EvilBossTests {
    private const float BaseGrabAcceleration = 70f;

    private readonly List<GameObject> createdObjects = new List<GameObject>();

    [TearDown]
    public void TearDown() {
        for (int i = createdObjects.Count - 1; i >= 0; i--) {
            if (createdObjects[i] != null) {
                Object.DestroyImmediate(createdObjects[i]);
            }
        }

        createdObjects.Clear();
    }

    // ---- Replacement at -1 morality ----

    [Test]
    public void ShouldReplaceBoss_FromMinusOneMorality() {
        Assert.AreEqual(-1f, EvilBossRules.DefaultMoralityThreshold);
        Assert.IsTrue(EvilBossRules.ShouldReplaceBoss(-1f));
        Assert.IsTrue(EvilBossRules.ShouldReplaceBoss(-1.5f));
        Assert.IsTrue(EvilBossRules.ShouldReplaceBoss(-42f));
        Assert.IsFalse(EvilBossRules.ShouldReplaceBoss(-0.99f));
        Assert.IsFalse(EvilBossRules.ShouldReplaceBoss(0f));
        Assert.IsFalse(EvilBossRules.ShouldReplaceBoss(5f));
    }

    [Test]
    public void ShouldReplaceBoss_UsesTheTunedThreshold() {
        Assert.IsTrue(EvilBossRules.ShouldReplaceBoss(-5f, -5f));
        Assert.IsFalse(EvilBossRules.ShouldReplaceBoss(-9f, -15f));
    }

    [Test]
    public void SelectBossPrefab_PicksEvilBossAtOrBelowThreshold() {
        GameObject boss = LoadPrefab(EvilBossPrefabBuilder.BossPrefabPath);
        GameObject evil = LoadPrefab(EvilBossPrefabBuilder.PrefabPath);
        EnemiesSpawner spawner = CreateSpawner(boss, evil);

        Assert.AreSame(evil, spawner.SelectBossPrefab(-1f));
        Assert.AreSame(evil, spawner.SelectBossPrefab(-25f));
        Assert.AreSame(boss, spawner.SelectBossPrefab(-0.5f));
        Assert.AreSame(boss, spawner.SelectBossPrefab(0f));
        Assert.AreSame(boss, spawner.SelectBossPrefab(3f));
    }

    [Test]
    public void SelectBossPrefab_FallsBackToResourcesEvilBoss() {
        GameObject boss = LoadPrefab(EvilBossPrefabBuilder.BossPrefabPath);
        EnemiesSpawner spawner = CreateSpawner(boss, null);

        GameObject selected = spawner.SelectBossPrefab(-11f);
        Assert.IsNotNull(selected);
        Assert.AreNotSame(boss, selected);
        Assert.IsTrue(EvilBossRules.IsEvilBoss(selected.GetComponent<EvilBossBrain>()));
    }

    [Test]
    public void EnemyManager_AssignsEvilBossAndMinusOneThreshold() {
        GameObject manager = LoadPrefab(EvilBossPrefabBuilder.EnemyManagerPath);
        var spawner = manager.GetComponentInChildren<EnemiesSpawner>(true);
        Assert.IsNotNull(spawner);
        var so = new SerializedObject(spawner);
        Assert.AreSame(LoadPrefab(EvilBossPrefabBuilder.PrefabPath), so.FindProperty("evilBossPrefab").objectReferenceValue);
        Assert.AreEqual(-1f, spawner.EvilBossMoralityThreshold);
    }

    [Test]
    public void ResolveCurrentMorality_ReadsThePlayerStats() {
        var player = new GameObject("Player");
        createdObjects.Add(player);
        player.AddComponent<PlayerBrain>();
        var state = player.AddComponent<RobotStateController>();
        state.Stats = new RobotStats { Morality = -12f };

        Assert.AreEqual(-12f, EvilBossRules.ResolveCurrentMorality());
    }

    // ---- Stats compared with the Boss ----

    [Test]
    public void EvilBoss_HasMuchMoreHealthThanTheBoss() {
        RobotStats boss = new EnemyRobotFactory(3).CreateRobot();
        RobotStats evil = new EvilBossRobotFactory().CreateRobot();

        Assert.GreaterOrEqual(evil.MaxHealth, boss.MaxHealth * 3f, "Beaucoup de vie");
        Assert.AreEqual(evil.MaxHealth, evil.CurrentHealth);
        Assert.AreEqual(EvilBossRules.RobotName, evil.RobotName);
    }

    [Test]
    public void EvilBoss_HitsMuchHarderThanTheBoss() {
        int bossDamage = LoadPrefab(EvilBossPrefabBuilder.BossPrefabPath)
            .GetComponentsInChildren<AttackHitbox>(true).Max(h => h.damage);
        GameObject evil = LoadPrefab(EvilBossPrefabBuilder.PrefabPath);
        var brain = evil.GetComponent<EvilBossBrain>();
        AttackHitbox[] hitboxes = evil.GetComponentsInChildren<AttackHitbox>(true);

        Assert.GreaterOrEqual(brain.AttackDamage, bossDamage * 3, "Attaque très fort");
        Assert.AreEqual(2, hitboxes.Length, "One hitbox per forearm, like the player.");
        foreach (AttackHitbox hitbox in hitboxes) {
            Assert.AreEqual(brain.AttackDamage, hitbox.damage, hitbox.name);
        }
    }

    [Test]
    public void EvilBoss_AttacksLessOftenThanTheBoss() {
        var bossAttack = LoadPrefab(EvilBossPrefabBuilder.BossPrefabPath).GetComponent<RobotAttackController>();
        var so = new SerializedObject(bossAttack);
        float bossLongestInterval = so.FindProperty("attackCooldown").floatValue
            + so.FindProperty("attackWindupRange").vector2Value.y;
        var brain = LoadPrefab(EvilBossPrefabBuilder.PrefabPath).GetComponent<EvilBossBrain>();

        Assert.Greater(brain.MinimumAttackInterval, bossLongestInterval * 2f, "Attaque moins souvent");
        Assert.Greater(brain.WindupDuration, 0f, "The heavy blow is telegraphed.");
    }

    [Test]
    public void EvilBoss_IsBiggerThanTheBoss() {
        GameObject boss = LoadPrefab(EvilBossPrefabBuilder.BossPrefabPath);
        GameObject evil = LoadPrefab(EvilBossPrefabBuilder.PrefabPath);

        float evilHeight = EvilBossBodyMetrics.ColliderHeight(evil);
        float bossHeight = EvilBossBodyMetrics.ColliderHeight(boss);
        Assert.Greater(evilHeight, bossHeight * 1.1f, "Grand et imposant");
        Assert.Greater(EvilBossBodyMetrics.SpriteHeight(evil), bossHeight * 1.1f);
    }

    [Test]
    public void EvilBoss_FitsUnderARoomCeilingWithMargin() {
        GameObject evil = LoadPrefab(EvilBossPrefabBuilder.PrefabPath);
        float drawnHeight = EvilBossBodyMetrics.SpriteHeight(evil);
        float bodyHeight = EvilBossBodyMetrics.ColliderHeight(evil);

        Assert.LessOrEqual(drawnHeight, EvilBossPrefabBuilder.MaxStandingHeight + 0.01f, "Drawn height");
        Assert.LessOrEqual(bodyHeight, EvilBossPrefabBuilder.MaxStandingHeight + 0.01f, "Body height");
        Assert.GreaterOrEqual(EvilBossPrefabBuilder.RoomHeight - Mathf.Max(drawnHeight, bodyHeight), 1f,
            "At least one unit between the horns and the ceiling.");
    }

    [Test]
    public void EvilBoss_EverySpriteStaysOnItsBone() {
        GameObject evil = LoadPrefab(EvilBossPrefabBuilder.PrefabPath);
        int checkedSprites = 0;
        foreach (SpriteRenderer renderer in evil.GetComponentsInChildren<SpriteRenderer>(true)) {
            if (!EvilBossBodyMetrics.IsBodySprite(renderer) || !renderer.name.StartsWith("EvilBoss_")) {
                continue;
            }

            Transform bone = renderer.transform.parent;
            Assert.IsTrue(bone.name.EndsWith("_Bone"), $"{renderer.name} rides {bone.name}, not a bone.");
            Assert.IsNotNull(bone.GetComponent<Rigidbody2D>(), $"{renderer.name} must ride a physical puppet bone.");
            var box = bone.GetComponent<BoxCollider2D>();
            Assert.IsNotNull(box, bone.name);

            Vector2 boneCenter = EvilBossBodyMetrics.BoxCenter(box, out float boneLength);
            Vector2 spriteCenter = EvilBossBodyMetrics.SpriteCenter(renderer);
            float allowed = renderer.sprite.name == EvilBossPrefabBuilder.HornsSprite ? boneLength : boneLength * 0.5f;
            Assert.LessOrEqual(Vector2.Distance(spriteCenter, boneCenter), allowed,
                $"{renderer.name} is {Vector2.Distance(spriteCenter, boneCenter):F2} from the centre of {bone.name} (length {boneLength:F2}).");
            checkedSprites++;
        }

        Assert.AreEqual(14, checkedSprites);
    }

    [Test]
    public void EvilBoss_ShinsReachTheKnees() {
        GameObject evil = LoadPrefab(EvilBossPrefabBuilder.PrefabPath);
        int shins = 0;
        foreach (SpriteRenderer renderer in evil.GetComponentsInChildren<SpriteRenderer>(true)) {
            if (renderer.sprite == null || !renderer.sprite.name.StartsWith("EvilBoss_Shin")) {
                continue;
            }

            // In bone space the knee is the origin and the shin hangs along +x: no gap under the thigh.
            Transform bone = renderer.transform.parent;
            Bounds local = renderer.sprite.bounds;
            Vector3 top = renderer.transform.TransformPoint(new Vector3(0f, local.max.y, 0f));
            float topAlongBone = bone.InverseTransformPoint(top).x;
            Assert.LessOrEqual(topAlongBone, 0f, $"{renderer.name} stops {topAlongBone:F2} under the knee.");
            shins++;
        }

        Assert.AreEqual(2, shins);
    }

    [Test]
    public void EvilBoss_StandsUpright() {
        GameObject evil = LoadPrefab(EvilBossPrefabBuilder.PrefabPath);
        float Center(string bone) {
            Transform t = evil.GetComponentsInChildren<Transform>(true).First(x => x.name == bone && x.GetComponent<Rigidbody2D>() != null);
            return EvilBossBodyMetrics.BoxCenter(t.GetComponent<BoxCollider2D>(), out _).y;
        }

        Assert.Greater(Center("Head_Bone"), Center("Body_Bone"));
        Assert.Greater(Center("Body_Bone"), Center("Hips_Bone"));
        Assert.Greater(Center("Hips_Bone"), Center("LUpLeg_Bone"));
        Assert.Greater(Center("LUpLeg_Bone"), Center("LFoot_Bone"));
        Assert.Greater(Center("RUpLeg_Bone"), Center("RFoot_Bone"));
    }

    // ---- Built like the player, driven by the AI ----

    [Test]
    public void EvilBoss_UsesThePlayerRigWithAiInsteadOfInputs() {
        GameObject evil = LoadPrefab(EvilBossPrefabBuilder.PrefabPath);
        Assert.AreSame(evil, Resources.Load<GameObject>(EvilBossRules.ResourcePath));
        Assert.AreEqual("Enemy", evil.tag);
        Assert.AreEqual(LayerMask.NameToLayer("Enemy"), evil.layer);

        Assert.IsNull(evil.GetComponent<PlayerBrain>());
        Assert.IsNull(evil.GetComponent<PlayerMovementController>());
        Assert.IsNull(evil.GetComponent<PlayerInputReader>());
        Assert.IsNotNull(evil.GetComponent<RobotLocomotionController>());
        Assert.IsNotNull(evil.GetComponent<EvilBossMovementController>());
        Assert.IsNotNull(evil.GetComponent<EvilBossBrain>());
        Assert.IsNotNull(evil.GetComponentInChildren<CowboyGrabController>(true));
        Assert.IsNotNull(evil.GetComponentInChildren<SimpleAttackController>(true));
        Assert.AreEqual(2, evil.GetComponentsInChildren<GrabHandAttractor>(true).Length);
        Assert.IsNotNull(evil.GetComponentInChildren<Animator>(true), "Walks with the player's master animation.");

        var input = evil.GetComponent<EvilBossInput>();
        var arms = new SerializedObject(evil.GetComponent<ArmTargetController>());
        Assert.AreSame(input, arms.FindProperty("inputSource").objectReferenceValue);
        var aim = new SerializedObject(evil.GetComponentInChildren<ArcTargetFollower>(true));
        Assert.AreSame(input, aim.FindProperty("inputSource").objectReferenceValue);
        var movement = new SerializedObject(evil.GetComponent<EvilBossMovementController>());
        Assert.IsNotNull(movement.FindProperty("bodyReference").objectReferenceValue);
    }

    [Test]
    public void EvilBoss_IsDrawnOnlyWithTheUserDrawing() {
        GameObject evil = LoadPrefab(EvilBossPrefabBuilder.PrefabPath);
        var drawnRenderers = evil.GetComponentsInChildren<SpriteRenderer>(true)
            .Where(r => r.sprite != null && r.GetComponent<AttackHitbox>() == null && r.GetComponent<GrabHandAttractor>() == null)
            .Where(r => r.enabled)
            .ToList();

        Assert.AreEqual(14, drawnRenderers.Count, "Horns, head, 4 spine pieces, 4 arm pieces, 4 leg pieces.");
        foreach (SpriteRenderer renderer in drawnRenderers) {
            Assert.AreEqual(EvilBossPrefabBuilder.DrawingPath, AssetDatabase.GetAssetPath(renderer.sprite), renderer.name);
        }
    }

    // ---- Grab ----

    [Test]
    public void EvilBossGrabResistance_IsAtLeastTheBoss() {
        AssertAtLeastAsHard(EnemyGrabResistance.DefaultEvilBoss, EnemyGrabResistance.DefaultBoss);
        EnemyGrabResistanceSettings settings = EnemyGrabResistanceSettings.LoadDefault();
        Assert.IsNotNull(settings);
        AssertAtLeastAsHard(settings.GetProfile(EnemyGrabResistanceType.EvilBoss), settings.GetProfile(EnemyGrabResistanceType.Boss));
        Assert.AreEqual(EnemyGrabResistance.DefaultEvilBoss.GrabStrength,
            EnemyGrabResistance.GetDefaultProfile(EnemyGrabResistanceType.EvilBoss).GrabStrength);
    }

    [Test]
    public void EvilBossPrefab_UsesEvilBossGrabResistance() {
        var grabbable = LoadPrefab(EvilBossPrefabBuilder.PrefabPath).GetComponent<EnemyGrabbable>();
        Assert.IsNotNull(grabbable);
        Assert.AreEqual(EnemyGrabResistanceType.EvilBoss, grabbable.ResolveResistanceType());
        Assert.IsTrue(grabbable.PausesBehaviour(grabbable.GetComponent<EvilBossBrain>()));
    }

    [Test]
    public void EnemyGrabbable_CannotBeGrabbedByItsOwnHands() {
        var robot = new GameObject("Robot");
        createdObjects.Add(robot);
        robot.AddComponent<Rigidbody2D>();
        var ownInventory = robot.AddComponent<Inventory>();
        var grabbable = robot.AddComponent<EnemyGrabbable>();
        var other = new GameObject("Other");
        createdObjects.Add(other);
        var otherInventory = other.AddComponent<Inventory>();

        Assert.IsFalse(grabbable.CanBeGrabbed(ownInventory));
        Assert.IsTrue(grabbable.CanBeGrabbed(otherInventory));
    }

    [Test]
    public void Player_CanOnlyBeGrabbedByAnEvilBoss() {
        var player = new GameObject("Player");
        createdObjects.Add(player);
        var playerInventory = player.AddComponent<Inventory>();
        var evil = new GameObject("Evil");
        createdObjects.Add(evil);
        var evilInventory = evil.AddComponent<Inventory>();
        evil.AddComponent<EvilBossBrain>();
        var worker = new GameObject("Worker");
        createdObjects.Add(worker);
        var workerInventory = worker.AddComponent<Inventory>();

        Assert.IsTrue(PlayerGrabbableByEnemy.IsAllowedGrabber(evilInventory, player.transform));
        Assert.IsFalse(PlayerGrabbableByEnemy.IsAllowedGrabber(playerInventory, player.transform), "Not by its own hands.");
        Assert.IsFalse(PlayerGrabbableByEnemy.IsAllowedGrabber(workerInventory, player.transform));
        Assert.IsFalse(PlayerGrabbableByEnemy.IsAllowedGrabber(null, player.transform));
        Assert.AreSame(PlayerGrabbableByEnemy.Ensure(player), PlayerGrabbableByEnemy.Ensure(player));
    }

    // ---- AI inputs ----

    [Test]
    public void EvilBossInput_DrivesTheArmModesLikeThePlayerButtons() {
        var go = new GameObject("Input");
        createdObjects.Add(go);
        var input = go.AddComponent<EvilBossInput>();

        input.SetGrabHeld(CowboyArmSide.Left, true);
        input.SetAttackHeld(CowboyArmSide.Left, true);
        Assert.AreEqual(PlayerArmMode.Attack, PlayerArmModeResolver.Resolve(
            input.LeftGrabHeld, input.LeftGrabPressSequence, input.LeftAttackHeld, input.LeftAttackPressSequence));
        Assert.IsTrue(input.LeftAttackDown);

        input.SetAttackHeld(CowboyArmSide.Left, false);
        Assert.IsTrue(input.LeftAttackUp);
        Assert.AreEqual(PlayerArmMode.Grab, PlayerArmModeResolver.Resolve(
            input.LeftGrabHeld, input.LeftGrabPressSequence, input.LeftAttackHeld, input.LeftAttackPressSequence));

        input.SetAim(new Vector2(3f, 4f));
        Assert.AreEqual(1f, input.Aim.magnitude, 0.0001f, "Stick aim is clamped to full reach.");
        input.ReleaseAll();
        Assert.IsFalse(input.LeftGrabHeld || input.RightGrabHeld || input.LeftAttackHeld || input.RightAttackHeld);
    }

    [Test]
    public void IsTargetInReach_IgnoresPlayersOnAnotherFloor() {
        Assert.IsTrue(EvilBossBrain.IsTargetInReach(new Vector2(5f, 1f), 16f, 5f));
        Assert.IsFalse(EvilBossBrain.IsTargetInReach(new Vector2(20f, 0f), 16f, 5f));
        Assert.IsFalse(EvilBossBrain.IsTargetInReach(new Vector2(2f, 8f), 16f, 5f));
    }

    private EnemiesSpawner CreateSpawner(GameObject boss, GameObject evil) {
        var go = new GameObject("Spawner");
        createdObjects.Add(go);
        var spawner = go.AddComponent<EnemiesSpawner>();
        var so = new SerializedObject(spawner);
        so.FindProperty("bossPrefab").objectReferenceValue = boss;
        so.FindProperty("evilBossPrefab").objectReferenceValue = evil;
        so.ApplyModifiedPropertiesWithoutUndo();
        return spawner;
    }

    private static GameObject LoadPrefab(string path) {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        Assert.IsNotNull(prefab, path);
        return prefab;
    }

    private static void AssertAtLeastAsHard(EnemyGrabResistanceProfile evil, EnemyGrabResistanceProfile boss) {
        Assert.LessOrEqual(evil.GrabStrength, boss.GrabStrength, "grab strength");
        Assert.GreaterOrEqual(evil.MaxResistanceAcceleration, boss.MaxResistanceAcceleration, "pull-back");
        Assert.LessOrEqual(evil.AnchorFollowSpeed, boss.AnchorFollowSpeed, "anchor follow");
        Assert.LessOrEqual(
            EnemyGrabResistance.NetDragAcceleration(BaseGrabAcceleration, evil),
            EnemyGrabResistance.NetDragAcceleration(BaseGrabAcceleration, boss),
            "net drag");
    }
}
