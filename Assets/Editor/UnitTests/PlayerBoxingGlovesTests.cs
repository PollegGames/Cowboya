using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.U2D;

/// <summary>
/// The boxing glove kit of Cowboy_Player (PlayerBoxingGlovesBuilder): a glove on each hand bone, off by default,
/// gloved punch hitboxes that hit much harder, the Boxing cartridge, and ApplyBody switching between the
/// body modifications.
/// </summary>
public class PlayerBoxingGlovesTests {
    private const string PlayerPath = PlayerBoxingGlovesBuilder.PlayerPrefabPath;

    [Test]
    public void Player_HasAGloveOnEachHand_Off() {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPath);
        RobotBoxingGloves kit = prefab.GetComponent<RobotBoxingGloves>();
        Assert.IsNotNull(kit, "no glove kit in Cowboy_Player");
        Assert.IsFalse(kit.GlovesOn, "the player fights bare-handed until the Boxing cartridge is installed");
        Assert.AreEqual(2, kit.Gloves.Length);

        foreach (RobotBoxingGloves.Glove glove in kit.Gloves) {
            Assert.IsNotNull(glove.Art);
            Assert.IsFalse(glove.Art.activeSelf);
            StringAssert.EndsWith("Hand_Bone", glove.Art.transform.parent.name, "the glove follows its hand bone");
            Assert.AreEqual(glove.Art.transform.parent, glove.Hitbox.transform.parent, "glove and punch hitbox share the hand");
            Assert.IsTrue(glove.Hand.enabled);
            var renderer = glove.Art.GetComponent<SpriteRenderer>();
            Assert.AreEqual(PlayerBoxingGlovesBuilder.GloveDrawingPath, AssetDatabase.GetAssetPath(renderer.sprite));
            Assert.AreEqual(glove.Hand.sortingOrder, renderer.sortingOrder, "drawn where the forearm is drawn");
            Assert.Less(glove.Art.transform.localPosition.z, 0f, "a bit closer to the camera: in front of the forearm");
            AssertCuffOnForearmMiddle(glove, renderer);
            Assert.Greater(glove.BoxSize.x, 0.5f);
            Assert.Greater(glove.BoxSize.y, 0.5f);
        }

        Assert.AreNotEqual(kit.Gloves[0].Art.GetComponent<SpriteRenderer>().flipX, kit.Gloves[1].Art.GetComponent<SpriteRenderer>().flipX,
            "one glove is mirrored: both thumbs face the body");
        Assert.Greater(kit.GloveDamage, kit.Gloves[0].Hitbox.damage * 2, "a gloved punch hurts much more");
    }

    [Test]
    public void SetGlovesOn_GivesTheHitboxTheGloveShapeAndPower_AndOffRestoresTheBareHand() {
        Scene scene = EditorSceneManager.NewPreviewScene();
        try {
            var player = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPath), scene);
            RobotBoxingGloves kit = player.GetComponent<RobotBoxingGloves>();
            Invoke(kit, "Awake");
            RobotBoxingGloves.Glove glove = kit.Gloves[0];
            Transform hitbox = glove.Hitbox.transform;
            var box = glove.Hitbox.GetComponent<BoxCollider2D>();
            Vector3 barePosition = hitbox.localPosition;
            Vector2 bareSize = box.size;
            int bareDamage = glove.Hitbox.damage;
            Vector2 barePush = glove.Hitbox.PushForce;

            kit.SetGlovesOn(true);
            Assert.IsTrue(glove.Art.activeSelf);
            Assert.IsTrue(glove.Hand.enabled, "the drawn forearm stays visible above the glove");
            Assert.AreEqual(kit.GloveDamage, glove.Hitbox.damage);
            Assert.AreEqual(kit.GlovePushForce, glove.Hitbox.PushForce);
            Assert.AreEqual(0f, Vector3.Distance(glove.Art.transform.position, hitbox.position), 0.001f, "the hitbox sits on the glove");
            Assert.AreEqual(glove.BoxSize, box.size);

            kit.SetGlovesOn(false);
            Assert.IsFalse(glove.Art.activeSelf);
            Assert.IsTrue(glove.Hand.enabled);
            Assert.AreEqual(bareDamage, glove.Hitbox.damage);
            Assert.AreEqual(barePush, glove.Hitbox.PushForce);
            Assert.AreEqual(barePosition, hitbox.localPosition);
            Assert.AreEqual(bareSize, box.size);
        } finally {
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    [Test]
    public void ApplyBody_BoxingAndWheelsStack_NormalTakesBothOff() {
        Scene scene = EditorSceneManager.NewPreviewScene();
        try {
            var player = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPath), scene);
            RobotBoxingGloves kit = player.GetComponent<RobotBoxingGloves>();
            RobotWheelDrive drive = player.GetComponent<RobotWheelDrive>();
            Invoke(kit, "Awake");
            Invoke(drive, "Awake");

            Assert.IsTrue(RobotModifications.ApplyBody(ModificationId.Boxing, player));
            Assert.IsTrue(kit.GlovesOn);
            Assert.IsFalse(drive.WheelsOn);
            Assert.IsFalse(RobotModifications.ApplyBody(ModificationId.Boxing, player), "already gloved");
            Assert.IsFalse(RobotModifications.ApplyBody(ModificationId.Sample, player));
            Assert.IsTrue(kit.GlovesOn, "the Sample cartridge keeps the gloves");

            Assert.IsTrue(RobotModifications.ApplyBody(ModificationId.Wheels, player));
            Assert.IsTrue(kit.GlovesOn, "the wheels keep the gloves");
            Assert.IsTrue(drive.WheelsOn);

            Assert.IsFalse(RobotModifications.ApplyBody(ModificationId.Boxing, player), "already gloved, on wheels");
            Assert.IsTrue(drive.WheelsOn, "the gloves keep the wheels");

            Assert.IsTrue(RobotModifications.ApplyBody(ModificationId.Normal, player));
            Assert.IsFalse(kit.GlovesOn);
            Assert.IsFalse(drive.WheelsOn);
        } finally {
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    [Test]
    public void EnergyCosts_WheelsAndGlovesCostMuchMore_AndBareBodyKeepsTheBaseCosts() {
        Scene scene = EditorSceneManager.NewPreviewScene();
        try {
            var player = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPath), scene);
            RobotBoxingGloves kit = player.GetComponent<RobotBoxingGloves>();
            RobotWheelDrive drive = player.GetComponent<RobotWheelDrive>();
            EnergyBot energy = player.GetComponent<EnergyBot>();
            Invoke(kit, "Awake");
            Invoke(drive, "Awake");
            Invoke(energy, "Awake");
            typeof(EnergyBot).GetField("stats", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(energy, new RobotStats { MaxEnergy = 100f, CurrentEnergy = 100f, AttackEnergyCost = 5f });

            RobotModifications.ApplyBodies(new ModificationId[0], player);
            float walk = energy.WalkCostPerSecond;
            Assert.AreEqual(5f, energy.AttackCost, "bare punch: the stats' cost");

            RobotModifications.ApplyBodies(new[] { ModificationId.Wheels, ModificationId.Boxing }, player);
            Assert.AreEqual(drive.RollingEnergyCostPerSecond, energy.WalkCostPerSecond);
            Assert.GreaterOrEqual(energy.WalkCostPerSecond, walk * 4f, "rolling drains the energy much faster than walking");
            Assert.AreEqual(kit.GloveAttackEnergyCost, energy.AttackCost);
            Assert.GreaterOrEqual(energy.AttackCost, 5f * 2f, "a gloved punch costs much more");
            Assert.GreaterOrEqual(energy.FaintRecoveryThreshold, energy.AttackCost, "back up with at least one gloved punch");

            RobotModifications.ApplyBodies(new ModificationId[0], player);
            Assert.AreEqual(walk, energy.WalkCostPerSecond, "Normal cartridge: back to the walk cost");
            Assert.AreEqual(5f, energy.AttackCost);
        } finally {
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    [Test]
    public void ApplyBodies_GivesExactlyTheInstalledKits() {
        Scene scene = EditorSceneManager.NewPreviewScene();
        try {
            var player = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPath), scene);
            RobotBoxingGloves kit = player.GetComponent<RobotBoxingGloves>();
            RobotWheelDrive drive = player.GetComponent<RobotWheelDrive>();
            Invoke(kit, "Awake");
            Invoke(drive, "Awake");

            Assert.IsTrue(RobotModifications.ApplyBodies(new[] { ModificationId.Wheels, ModificationId.Boxing }, player));
            Assert.IsTrue(kit.GlovesOn);
            Assert.IsTrue(drive.WheelsOn);

            Assert.IsTrue(RobotModifications.ApplyBodies(new[] { ModificationId.Boxing }, player));
            Assert.IsTrue(kit.GlovesOn);
            Assert.IsFalse(drive.WheelsOn);

            Assert.IsTrue(RobotModifications.ApplyBodies(new ModificationId[0], player));
            Assert.IsFalse(kit.GlovesOn);
        } finally {
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    [Test]
    public void Record_WheelsAndBoxingStack_NormalClears_SampleChangesNothing() {
        var installed = new System.Collections.Generic.List<ModificationId>();
        RobotModifications.Record(installed, ModificationId.Boxing);
        RobotModifications.Record(installed, ModificationId.Wheels);
        RobotModifications.Record(installed, ModificationId.Boxing);
        CollectionAssert.AreEquivalent(new[] { ModificationId.Boxing, ModificationId.Wheels }, installed, "each kit once");

        RobotModifications.Record(installed, ModificationId.Sample);
        Assert.AreEqual(2, installed.Count);

        RobotModifications.Record(installed, ModificationId.Normal);
        CollectionAssert.IsEmpty(installed);
    }

    [Test]
    public void BoxingCartridge_IsBakedFromItsDrawing_AndIsNotInTheRoom() {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModificationMachinePrefabBaker.BoxingCartridgePrefabPath);
        Assert.IsNotNull(prefab, "BoxingModification.prefab not baked");
        Assert.AreEqual(ModificationId.Boxing, prefab.GetComponent<ModificationCartridge>().Modification);
        Sprite sprite = prefab.GetComponentInChildren<SpriteRenderer>().sprite;
        Assert.AreEqual(ModificationMachinePrefabBaker.ArtFolder + "BoxingModification.png", AssetDatabase.GetAssetPath(sprite));

        GameObject room = AssetDatabase.LoadAssetAtPath<GameObject>(ModificationMachinePrefabBaker.RoomPath);
        CollectionAssert.DoesNotContain(room.GetComponentsInChildren<ModificationCartridge>(true).Select(c => c.Modification).ToList(), ModificationId.Boxing,
            "added by LaboratoryTestCubeSeeder, not baked in the room");
    }

    [Test]
    public void EvilBoss_HasNoGloveKit() {
        GameObject boss = AssetDatabase.LoadAssetAtPath<GameObject>(EvilBossPrefabBuilder.PrefabPath);
        Assume.That(boss, Is.Not.Null);
        Assert.IsNull(boss.GetComponent<RobotBoxingGloves>());
    }

    [Test]
    public void GloveScale_AndThumbSide() {
        Assert.AreEqual(PlayerBoxingGlovesBuilder.GloveSizeOverHand, PlayerBoxingGlovesBuilder.GloveScale(2f, 2f), 0.001f);
        Assert.AreEqual(1f, PlayerBoxingGlovesBuilder.GloveScale(1f, 0f), 0.001f);
        Assert.IsTrue(PlayerBoxingGlovesBuilder.ThumbPointsOutward(Vector2.right, new Vector2(1f, -2f)));
        Assert.IsFalse(PlayerBoxingGlovesBuilder.ThumbPointsOutward(Vector2.right, new Vector2(-1f, -2f)));
    }

    [Test]
    public void CuffOnMiddle_HangsTheGloveDownFromTheMiddleOfTheForearm() {
        Vector2 centre = PlayerBoxingGlovesBuilder.CuffOnMiddle(new Vector2(0.8f, 0f), new Vector2(2f, 0f), gloveLength: 1.2f);
        Assert.AreEqual(1.4f, centre.x, 1e-4f);
        Assert.AreEqual(0f, centre.y, 1e-4f);
    }

    /// <summary>
    /// The top of the glove drawing (its cuff) is on the middle of the drawn forearm, in the bone's frame
    /// (the forearm's bind pose gives its middle; the glove is a child of the bone).
    /// </summary>
    private static void AssertCuffOnForearmMiddle(RobotBoxingGloves.Glove glove, SpriteRenderer gloveRenderer) {
        Sprite forearm = glove.Hand.sprite;
        Matrix4x4 bindPose = forearm.GetBindPoses()[0];
        Vector2 forearmMiddle = bindPose.MultiplyPoint3x4(forearm.bounds.center);
        Transform art = glove.Art.transform;
        Vector2 cuff = art.localPosition + art.localRotation * Vector3.Scale(art.localScale, new Vector3(0f, gloveRenderer.sprite.bounds.max.y, 0f));
        Assert.AreEqual(0f, Vector2.Distance(forearmMiddle, cuff), 0.01f, $"{art.name}: cuff {cuff} not on the forearm middle {forearmMiddle}");
    }

    private static void Invoke(object target, string method) {
        target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).Invoke(target, null);
    }
}
